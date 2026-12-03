<#
.SYNOPSIS
    Runs a batch of Dora's tests from a list, one after another, resumable and cancellable (docs/session.md section 221).

.DESCRIPTION
    Each line of the list is a test: 'template | ground | minutes | overrides'. For each test the runner writes a trial settings file (Autopilot-Dora-<test>.ini in her user data: Dora's base
    file, the test's ground ranged over the template's level, every other ground command, stop_after_minutes at a safety cap over the minutes (minutes x 3 + 30: the hunt order ends the test), the line's overrides), runs tools/dora.ps1 with -Hop and the hunt order
    for the minutes, then measures the run with tools/dora-measure.ps1 into the out folder's CSVs.
      Resume: <Out>/progress.json records each test pending | running | done | cancelled | failed with its times, saved at every change. A new start runs the first test not done; a test left
      running is run again once from its start, and a second time it is failed by name.
      Cancel: Ctrl-C, or a file named 'cancel' in the out folder, writes Dora's stop file: she goes home at her next safe point and logs off, the test is cancelled and the batch stops. A second
      Ctrl-C stops the test at once. A cancelled test runs again at the next start.
    The server is checked before each test, by the backend state the launchers read; when it is down the runner says so and exits. It never starts or stops the server.

.PARAMETER List
    The batch list (a text file; docs/session.md section 221 has the format).

.PARAMETER Out
    The batch's folder: progress.json, the CSVs, each run's console. Default: cache/dora-batch/<the list's name>. Give the same folder again to resume.

.PARAMETER Base
    Dora's base settings file. Default: her own Autopilot-Dora.ini in her user data; with none there, tools/templates/Autopilot-Qwinnie.ini (named in the log).

.PARAMETER GroundsDir
    A folder of generated grounds, passed to tools/dora.ps1 -GroundsDir.

.PARAMETER LandGraph
    Passed to tools/dora.ps1 -LandGraph: the grounds of -GroundsDir whose walks were proved on the land graph need it.

.PARAMETER FullScreen
    Passed to tools/dora.ps1.

.PARAMETER Graphics
    Passed to tools/dora.ps1 (high).

.PARAMETER NoMeasure
    Runs no measure after a test.

.PARAMETER Plan
    Reads the list and the progress, prints each test's settings file and command, and starts nothing.

.EXAMPLE
    pwsh -File tools/dora-batch.ps1 -List tools/templates/dora/batch-example.txt -Plan
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $List,
    [string] $Out = '',
    [string] $Base = '',
    [string] $GroundsDir = '',
    [string] $LandGraph = '',
    [switch] $FullScreen,
    [ValidateSet('', 'high')] [string] $Graphics = '',
    [switch] $NoMeasure,
    [switch] $Plan
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$pwshExe = (Get-Process -Id $PID).Path
Import-Module (Join-Path $PSScriptRoot 'lib/Toolchain.psm1') -Force -DisableNameChecking
Import-Module (Join-Path $PSScriptRoot 'lib/Dora.psm1') -Force -DisableNameChecking
Import-Module (Join-Path $PSScriptRoot 'lib/DoraBatch.psm1') -Force -DisableNameChecking

function Stop-Batch([string] $Why, [int] $Code = 1) { Write-Host "[batch] REFUSED: $Why"; exit $Code }

$templates = Join-Path $repoRoot 'tools/templates/dora'
$ladderPath = Join-Path $repoRoot 'src/Lifestone.Client/Session/Grounds/ladder/war-mage.json'
$topLevel = [int]((Get-Content -LiteralPath $ladderPath -Raw | ConvertFrom-Json).top_level)
$read = Read-DoraBatchList -Path $List -TemplatesFolder $templates
foreach ($p in $read.Problems) { Write-Host "[batch] list: $p" }
if ($read.Problems.Count -gt 0) { Stop-Batch "the list $List has $($read.Problems.Count) problem(s), named above" }
$tests = @($read.Tests)
$templateRead = @{}
foreach ($t in $tests) {
    if (-not $templateRead.ContainsKey($t.TemplatePath)) {
        try { $templateRead[$t.TemplatePath] = Read-DoraTemplate -Path $t.TemplatePath -TopLevel $topLevel } catch { Stop-Batch "test $($t.Id): $($_.Exception.Message)" }
    }
    $t.TemplateRead = $templateRead[$t.TemplatePath]
    $t.Range = Get-DoraLadderRange -LadderPath $ladderPath -Level $t.TemplateRead.Level
}

if (-not $Out) { $Out = Join-Path $repoRoot ('cache/dora-batch/' + [IO.Path]::GetFileNameWithoutExtension($List)) }
$Out = [IO.Path]::GetFullPath($Out)
$progressPath = Join-Path $Out 'progress.json'
$cancelFile = Join-Path $Out 'cancel'
$synced = Sync-DoraBatchProgress -Progress (Read-DoraBatchProgress -Path $progressPath) -Tests $tests -ListPath $List
foreach ($p in $synced.Problems) { Write-Host "[batch] progress: $p" }
if ($synced.Problems.Count -gt 0) { Stop-Batch "$progressPath does not match the list; named above" }
$progress = $synced.Progress

# Dora's base settings file: her own, else the committed climber's template (the game's first file with the sprint's lines), named.
$userData = Split-Path -Parent (Get-DoraPreferencesPath -RepoRoot $repoRoot)
if (-not $Base) {
    $Base = Join-Path $userData 'Autopilot-Dora.ini'
    if (-not (Test-Path -LiteralPath $Base -PathType Leaf)) {
        Write-Host "[batch] her base file $Base is not there yet: tools/templates/Autopilot-Qwinnie.ini stands in for it (its loot = on and buff_bot = on differ from her first file; the launcher keeps the buff bot off)"
        $Base = Join-Path $repoRoot 'tools/templates/Autopilot-Qwinnie.ini'
    }
}
if (-not (Test-Path -LiteralPath $Base -PathType Leaf)) { Stop-Batch "-Base: no file $Base" }
$baseText = Get-Content -LiteralPath $Base -Raw

function Get-TestCommand($Test, $Row) {
    $line = @('-NoProfile', '-File', (Join-Path $repoRoot 'tools/dora.ps1'), '-Level', "$($Test.TemplateRead.Level)", '-Hunt', $Test.Ground, '-HuntMinutes', "$($Test.Minutes)", '-Hop', '-Settings', "Dora-$($Test.Id)", '-Tag', $Row.tag)
    if ($Test.TemplateRead.HasStart) { $line += '-Build', $Test.TemplateRead.Path }
    if ($GroundsDir) { $line += '-GroundsDir', $GroundsDir }
    if ($LandGraph) { $line += '-LandGraph', $LandGraph }
    if ($FullScreen) { $line += '-FullScreen' }
    if ($Graphics) { $line += '-Graphics', $Graphics }
    return $line
}

Write-Host "[batch] list ${List}: $($tests.Count) test(s); out $Out; base $Base"
foreach ($row in $progress.tests) {
    $t = @($tests | Where-Object { $_.Id -eq $row.id })[0]
    Write-Host "[batch] $($row.id) $($row.status): level $($t.TemplateRead.Level) ($($t.TemplateRead.Name)), $($t.Ground) = $($t.Range), $($t.Minutes) min$(if ($row.why) { "; $($row.why)" })"
}
if ($Plan) {
    foreach ($t in $tests) {
        Write-Host "[batch] plan $($t.Id): settings file $(Join-Path $userData "Autopilot-Dora-$($t.Id).ini")"
        $text = New-DoraTrialSettingsText -BaseText $baseText -Ground $t.Ground -Range $t.Range -Minutes $t.Minutes -Overrides $t.Overrides
        foreach ($l in ($text -split "`n" | Where-Object { $_ -match '^\s*(gates|restock|leave_after_retreats|stop_at_level|stop_after_minutes|loot|buff_bot|pick|graphics|pc_window|mac_window|pc_ui_scale|mac_ui_scale)\s*=' -or $_ -match "^\s*$([regex]::Escape($t.Ground))\s*=" })) { Write-Host "    $l" }
        Write-Host "[batch] plan $($t.Id): pwsh $((Get-TestCommand $t @{ tag = '<run>' }) -join ' ')"
    }
    foreach ($n in $synced.Notes) { Write-Host "[batch] plan: at a start, $n" }
    Write-Host '[batch] -Plan: nothing was started'
    exit 0
}

New-Item -ItemType Directory -Force -Path $Out | Out-Null
$batchLog = Join-Path $Out 'batch.log'
function Write-Batch([string] $Line) {
    $stamped = "$([datetime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ')) $Line"
    Write-Host $stamped
    Add-Content -LiteralPath $batchLog -Value $stamped -Encoding utf8
}
foreach ($n in $synced.Notes) { Write-Batch "[batch] $n" }
Save-DoraBatchProgress -Progress $progress -Path $progressPath
if (Test-Path -LiteralPath $cancelFile) { Remove-Item -LiteralPath $cancelFile -Force; Write-Batch "[batch] the cancel file of an earlier cancel was removed: this start runs" }

$stopFile = Join-Path $repoRoot 'cache/avatar/dora/stop'
$runtime = Find-LifestoneServerRuntime -RepoRoot $repoRoot -AllowMissing
function Get-ServerDown {
    # The backend state the launchers read (tools/dora.ps1): the server is up when ACE runs with the Lifestone mod ready.
    if (-not $runtime) { return 'no backend is set up for this checkout (server/runtime)' }
    try {
        Import-Module (Join-Path (Split-Path -Parent $runtime) 'lib/LifestoneServer.psm1') -Force -DisableNameChecking
        $state = Get-LsBackendState (Get-LsConfig)
        if (-not $state.Ace) { return 'ACE is not running' }
        if (-not $state.ModReady) { return 'ACE runs, but the Lifestone mod is not ready' }
        return ''
    }
    catch { return "the backend's state could not be read: $($_.Exception.Message)" }
}

# Ctrl-C as a key, so the first one asks for a clean cancel and the launcher in the same console does not get it. Without a console (input redirected) the cancel file is the way.
$keys = $false
try { [Console]::TreatControlCAsInput = $true; $keys = $true } catch { Write-Batch '[batch] no console to read Ctrl-C from: cancel with the cancel file' }
$script:presses = 0
$readPresses = {
    $n = 0
    if ($keys) {
        try { while ([Console]::KeyAvailable) { $k = [Console]::ReadKey($true); if ($k.Key -eq 'C' -and ($k.Modifiers -band [ConsoleModifiers]::Control)) { $n++ } } } catch { }
    }
    return $n
}
if ($keys) { Write-Batch '[batch] Ctrl-C cancels the batch cleanly (she goes home first); a second Ctrl-C stops at once. A file named cancel in the out folder cancels too.' }

$runTest = {
    param($Test, $Row)
    $folder = Join-Path $Out $Row.id
    New-Item -ItemType Directory -Force -Path $folder | Out-Null
    $settingsText = New-DoraTrialSettingsText -BaseText $baseText -Ground $Test.Ground -Range $Test.Range -Minutes $Test.Minutes -Overrides $Test.Overrides
    New-Item -ItemType Directory -Force -Path $userData | Out-Null
    $settingsPath = Join-Path $userData "Autopilot-Dora-$($Test.Id).ini"
    [IO.File]::WriteAllText($settingsPath, $settingsText, [Text.UTF8Encoding]::new($false))
    if ((Get-Content -LiteralPath $settingsPath -Raw) -ne $settingsText) { return @{ Outcome = 'failed'; Why = "the settings file $settingsPath does not read back as written"; Folder = '' } }
    Copy-Item -LiteralPath $settingsPath -Destination (Join-Path $folder "Autopilot-Dora-$($Test.Id).ini") -Force
    Write-Batch "[batch] $($Row.id): settings file $settingsPath ($($Test.Ground) = $($Test.Range), stop_after_minutes = $(Get-DoraStopAfterMinutes $Test.Minutes), the hunt $($Test.Minutes) min)"
    $console = Join-Path $folder "$($Row.tag).console.txt"
    $stdin = Join-Path $folder 'stdin.txt'
    Set-Content -LiteralPath $stdin -Value '' -Encoding utf8
    $command = Get-TestCommand $Test $Row
    Write-Batch "[batch] $($Row.id): pwsh $($command -join ' ')"
    $p = Start-Process -FilePath $pwshExe -ArgumentList (($command | ForEach-Object { if ($_ -match '\s') { '"' + $_ + '"' } else { $_ } }) -join ' ') -WorkingDirectory $repoRoot -NoNewWindow -PassThru `
        -RedirectStandardOutput $console -RedirectStandardError "$console.err" -RedirectStandardInput $stdin
    try { $p.PriorityClass = 'BelowNormal' } catch { }
    $script:shown = 0
    $tail = {
        if (Test-Path -LiteralPath $console) {
            $lines = @(Get-Content -LiteralPath $console -ErrorAction SilentlyContinue)
            for ($i = $script:shown; $i -lt $lines.Count; $i++) { Write-Host "    $($lines[$i])" }
            $script:shown = $lines.Count
        }
    }
    $wait = Wait-DoraBatchChild -Process $p -CancelFile $cancelFile -StopFile $stopFile -ReadPresses $readPresses -OnTick $tail
    $run = Join-Path $repoRoot "cache/dora/$($Row.tag)"
    if ($wait.Cancelled) { return @{ Outcome = 'cancelled'; Why = $wait.Why; Folder = $run } }
    if ($wait.ExitCode -eq 0) { return @{ Outcome = 'done'; Why = ''; Folder = $run } }
    $last = [string](@(Get-Content -LiteralPath $console -ErrorAction SilentlyContinue | Where-Object { $_ -match '\[dora\] (FAIL|REFUSED)' }) | Select-Object -Last 1)
    return @{ Outcome = 'failed'; Why = $(if ($last) { $last.Trim() } else { "tools/dora.ps1 exit code $($wait.ExitCode); see $console" }); Folder = $run }
}

$measure = {
    param($Test, $Row, $Folder)
    if ($NoMeasure -or -not (Test-Path -LiteralPath (Join-Path $Folder 'dora.log'))) { return }
    $console = Join-Path (Join-Path $Out $Row.id) "$($Row.tag).measure.txt"
    & $pwshExe -NoProfile -File (Join-Path $PSScriptRoot 'dora-measure.ps1') -Run $Folder -Out $Out *> $console
    Write-Batch "[batch] $($Row.id): measured into $Out (exit code $LASTEXITCODE; $console)"
}

try {
    $stop = Invoke-DoraBatch -Progress $progress -ProgressPath $progressPath -Tests $tests -RunTest $runTest -ServerDown { Get-ServerDown } `
        -CancelAsked { (Test-Path -LiteralPath $cancelFile) -or ((& $readPresses) -gt 0) } -Measure $measure -Say { param($l) Write-Batch $l }
}
finally {
    if ($keys) { try { [Console]::TreatControlCAsInput = $false } catch { } }
}
$counts = ($progress.tests | Group-Object { $_.status } | ForEach-Object { "$($_.Name)=$($_.Count)" }) -join ' '
switch ($stop.Stop) {
    'finished' { Write-Batch "[batch] finished: $counts"; exit 0 }
    'cancelled' { if (Test-Path -LiteralPath $cancelFile) { Remove-Item -LiteralPath $cancelFile -Force }; Write-Batch "[batch] cancelled ($($stop.Why)): $counts; run it again to go on"; exit 2 }
    default { Write-Batch "[batch] stopped, the server is down ($($stop.Why)): $counts; run it again once the server is up"; exit 3 }
}

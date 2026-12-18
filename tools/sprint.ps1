<#
.SYNOPSIS
    The level ladder's sprint in one command, for a machine of your own: a fresh Qwinnie, with Koji the buff bot beside her,
    climbs from level 1 to the target level in one game window. Built for macOS; it runs on Windows and Linux too.

.DESCRIPTION
    Without -Go it only looks: it prints the plan, checks what the machine has (read-only) and says what is missing and how
    to get it. With -Go it runs the plan, each step checked before and after, and stops by name at the first failure:

      check, server setup, accounts, build, server, koji kit, koji run, climb

    Completed steps are skipped when you run it again (the server setup, the accounts, a running server, a running Koji).
    The climb creates Qwinnie in the game window: a Qwinnie already on this server is deleted and made again, and Koji's kit
    is topped up. That is why -Go is asked for.

    How she plays is her settings file, Autopilot-Qwinnie.ini in the game's user data, copied from
    tools/templates/Autopilot-Qwinnie.ini at her creation; this script passes no game option. The window and the UI scale
    of a Mac are that file's [Display] mac_window and mac_ui_scale. The run has no time cap. To end it cleanly, create the
    file cache/avatar/fresh/stop. No video is recorded (the recording is Windows-only). On a Mac the climb runs under
    caffeinate, so the machine does not sleep; no setting is changed.

    The first run on a new Mac will most likely show something this script and the docs did not foresee (docs/macos.md).

.PARAMETER Go
    Run the plan. Without it nothing is started.

.PARAMETER PlanOnly
    Print the plan and exit 0. No checks, no files, no processes.

.PARAMETER TargetLevel
    The level the run stops at (default 80 for M6, optionally 126).

.PARAMETER OutDir
    Where Koji's log and pid and the climb's logs go. Default cache/sprint/<UTC time>. It must not exist yet.

.PARAMETER Platform
    windows, macos or linux: print the plan for that system (for the tests). Default: this machine's.

.EXAMPLE
    pwsh -File tools/sprint.ps1
.EXAMPLE
    pwsh -File tools/sprint.ps1 -Go
#>
[CmdletBinding()]
param(
    [switch] $Go,
    [switch] $PlanOnly,
    [ValidateRange(2, 275)]
    [int] $TargetLevel = 80,
    [string] $OutDir = '',
    [ValidateSet('', 'windows', 'macos', 'linux')]
    [string] $Platform = ''
)
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
Set-Location $repoRoot
Import-Module (Join-Path $PSScriptRoot 'lib/Sprint.psm1') -Force -DisableNameChecking

function Write-Sprint([string] $Text) { Write-Host "[sprint] $Text" }
function Stop-Sprint([string] $Why) { Write-Host "[sprint] REFUSED: $Why"; exit 1 }

if (-not $Platform) { $Platform = Get-SprintPlatform }
if (-not $OutDir) { $OutDir = Join-Path (Join-Path 'cache' 'sprint') ([DateTime]::UtcNow.ToString('yyyyMMddTHHmmssZ')) }
if (-not [IO.Path]::IsPathRooted($OutDir)) { $OutDir = Join-Path $repoRoot $OutDir }
$climbDir = Join-Path $OutDir 'climb'
$plan = @(Get-SprintPlan -Platform $Platform -TargetLevel $TargetLevel -OutDir $climbDir)

Write-Sprint "plan for $Platform, target level $TargetLevel, output $OutDir"
for ($i = 0; $i -lt $plan.Count; $i++) {
    Write-Sprint "$($i + 1)/$($plan.Count) $($plan[$i].Name): $($plan[$i].Why)"
    foreach ($command in $plan[$i].Commands) { Write-Sprint "    $command" }
}
if ($PlanOnly) { Write-Sprint '-PlanOnly: nothing was started'; exit 0 }

# --- 1. check (read-only) ---
$problems = 0
foreach ($need in @(Get-SprintPreflight -RepoRoot $repoRoot -Platform $Platform)) {
    if ($need.Ok -and -not $need.Fix) { Write-Sprint "ok: $($need.Name): $($need.Detail)" }
    elseif ($need.Ok) { Write-Sprint "note: $($need.Name): $($need.Detail). $($need.Fix)" }
    else { $problems++; Write-Sprint "MISSING: $($need.Name): $($need.Detail). $($need.Fix)" }
}
if ($problems -gt 0) { Stop-Sprint "$problems thing(s) missing (above); nothing was started" }
if (-not $Go) { Write-Sprint 'ready. Run again with -Go to start: it creates Qwinnie in the game window (deleting a Qwinnie already on this server) and tops up Koji''s kit.'; exit 0 }
if (Test-Path -LiteralPath $OutDir) { Stop-Sprint "$OutDir exists: a sprint writes a folder of its own" }

# --- the environment of every dotnet process (CLAUDE.md, "Machine safety") ---
Import-Module (Join-Path $PSScriptRoot 'lib/Toolchain.psm1') -Force -DisableNameChecking
$dotnetRoot = Find-LifestoneDotnetRoot
$env:DOTNET_ROOT = $dotnetRoot
$env:PATH = "$dotnetRoot$([IO.Path]::PathSeparator)$env:PATH"
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$pwshExe = (Get-Process -Id $PID).Path

function Invoke-SprintCommand([string] $What, [string] $File, [string[]] $Arguments) {
    Write-Sprint "$What"
    & $File @Arguments
    if ($LASTEXITCODE -ne 0) { Stop-Sprint "$What failed with exit code $LASTEXITCODE" }
}

# --- 2. server setup ---
Invoke-SprintCommand 'server setup' $pwshExe @('-NoProfile', '-File', 'server/setup-server.ps1')
$runtime = Find-LifestoneServerRuntime -RepoRoot $repoRoot
Import-Module (Join-Path $repoRoot 'server/lib/LifestoneServer.psm1') -Force -DisableNameChecking
$cfg = Get-LsConfig

# --- 3. accounts (names only; no password is read out) ---
foreach ($account in @('qwinnie', 'buffbot')) {
    $keys = @(Get-LsSecretsAccounts (Get-LsSecrets $cfg) | ForEach-Object { $_.Key })
    if ($keys -contains $account) { Write-Sprint "account ${account}: already there"; continue }
    Invoke-SprintCommand "account $account" $pwshExe @('-NoProfile', '-File', 'server/setup-server.ps1', '-AddAccount', $account)
    $after = @(Get-LsSecretsAccounts (Get-LsSecrets $cfg) | ForEach-Object { $_.Key })
    if ($after -notcontains $account) { Stop-Sprint "account $account was not added to the server's secrets" }
}

# --- 4. build ---
Invoke-SprintCommand 'build' (Join-Path $dotnetRoot (Get-LifestoneExe)) @('build', 'Lifestone.slnx', '--disable-build-servers')

# --- 5. server ---
$state = Get-LsBackendState $cfg
if ([bool]$state.Ace -and [bool]$state.ModReady) { Write-Sprint 'server: already up with the Lifestone mod ready' }
else {
    Invoke-SprintCommand 'server start' $pwshExe @('-NoProfile', '-File', 'server/start-server.ps1')
    $state = Get-LsBackendState $cfg
    if (-not ([bool]$state.Ace -and [bool]$state.ModReady)) { Stop-Sprint 'the server did not come up with the Lifestone mod ready (server/runtime/logs)' }
}

# --- 6 and 7. Koji ---
Import-Module (Join-Path $PSScriptRoot 'lib/KojiDesk.psm1') -Force -DisableNameChecking
$desk = Join-Path $runtime 'buffbot/desk'
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$dotnet = Join-Path $dotnetRoot (Get-LifestoneExe)
$headless = @('run', '--disable-build-servers', '--no-build', '--project', 'src/Lifestone.Headless', '--')
if (Test-KojiDeskOnline -Desk $desk) { Write-Sprint 'koji: his desk is already online; kit and run skipped' }
else {
    Invoke-SprintCommand 'koji kit' $dotnet ($headless + @('--scenario=bot-create', '--account=buffbot'))
    $kojiLog = Join-Path $OutDir 'koji.log'
    $start = @{ FilePath = $dotnet; ArgumentList = ($headless + @('--scenario=bot-run', '--account=buffbot')); WorkingDirectory = $repoRoot; RedirectStandardOutput = $kojiLog; RedirectStandardError = "$kojiLog.err"; PassThru = $true }
    if ($Platform -eq 'windows') { $start.WindowStyle = 'Hidden' }
    $koji = Start-Process @start
    Set-Content -LiteralPath (Join-Path $OutDir 'koji.pid') -Value "$($koji.Id)" -Encoding utf8
    Write-Sprint "koji run: started (pid $($koji.Id), log $kojiLog); stop him after the sprint with: Stop-Process -Id $($koji.Id)"
    $deadline = [DateTime]::UtcNow.AddSeconds(240)
    while (-not (Test-KojiDeskOnline -Desk $desk)) {
        if ($koji.HasExited) { Stop-Sprint "koji's process ended with exit code $($koji.ExitCode) before his desk opened; read $kojiLog and $kojiLog.err" }
        if ([DateTime]::UtcNow -gt $deadline) { Stop-Sprint "koji's desk did not open within 240 s; read $kojiLog and $kojiLog.err (his process is still running, pid $($koji.Id))" }
        Start-Sleep -Seconds 3
    }
    Write-Sprint 'koji run: his desk is online'
}

# --- 8. climb ---
$climbArguments = Get-SprintClimbArguments -Platform $Platform -TargetLevel $TargetLevel -OutDir $climbDir
$file = $pwshExe
if ($Platform -eq 'macos') { $climbArguments = @('-dimsu', $pwshExe) + $climbArguments; $file = 'caffeinate' }
$console = Join-Path $OutDir 'climb-console.txt'
Write-Sprint "climb: started; its console is $console; to end it cleanly create cache/avatar/fresh/stop"
& $file @climbArguments *> $console
Write-Sprint "climb: ended with exit code $LASTEXITCODE; Koji is still running (pid in $(Join-Path $OutDir 'koji.pid')) until you stop him"
exit $LASTEXITCODE

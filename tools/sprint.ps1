<#
.SYNOPSIS
    The level ladder's sprint in one command, for a machine of your own: a fresh Qwinnie, with Koji the buff bot beside her,
    climbs from level 1 to the target level in one game window. Built for macOS; it runs on Windows and Linux too.

.DESCRIPTION
    Without -Go it only looks: it prints the plan, checks what the machine has (read-only) and says what is missing and how
    to get it. With -Go it runs the plan, each step checked before and after, and stops by name at the first failure:

      check, server setup, accounts, build, server, koji kit, koji run, climb

    A healthy main backend is reused. A fresh sprint clears Qwinnie's bank with Koji online, then runs his kit
    and starts him on this checkout's build. His new desk must confirm the reset before the climb can start.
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
    The level the run stops at. By default Qwinnie's clock freezes at 80 and she keeps playing to 126.
    Use -TargetLevel 80 to finish at the timed milestone.

.PARAMETER OutDir
    Where the character JSON archive, Koji's log and pid and the climb's logs go. Default cache/sprint/<UTC time>. It must not exist yet.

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
    [int] $TargetLevel = 126,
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

Import-Module (Join-Path $PSScriptRoot 'lib/Toolchain.psm1') -Force -DisableNameChecking
$serverRoot = Get-LifestoneServerRoot -RepoRoot $repoRoot
$runtime = Join-Path $serverRoot 'runtime'
$desk = Join-Path $runtime 'buffbot/desk'
if (-not $Platform) { $Platform = Get-SprintPlatform }
if (-not $OutDir) { $OutDir = Join-Path (Join-Path 'cache' 'sprint') ([DateTime]::UtcNow.ToString('yyyyMMddTHHmmssZ')) }
if (-not [IO.Path]::IsPathRooted($OutDir)) { $OutDir = Join-Path $repoRoot $OutDir }
$climbDir = Join-Path $OutDir 'climb'
$plan = @(Get-SprintPlan -Platform $Platform -TargetLevel $TargetLevel -OutDir $climbDir -ServerRoot $serverRoot)

Write-Sprint "client $repoRoot"
Write-Sprint "backend $runtime"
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
Import-Module (Join-Path $PSScriptRoot 'lib/KojiDesk.psm1') -Force -DisableNameChecking
$stopFile = Join-Path $repoRoot 'cache/avatar/fresh/stop'
if (Test-Path -LiteralPath $stopFile) { Stop-Sprint "The stop file $stopFile would end the run immediately." }
if (Test-KojiDeskOnline $desk) {
    $snapshot = Get-KojiSnapshot $desk
    if (!$snapshot) { Stop-Sprint 'Koji status and inventory disagree. Check the desk before a reset.' }
    Write-Sprint "Koji is online. A fresh sprint will clear $($snapshot.Pieces.Count) Qwinnie bank items and restart him."
} else { Write-Sprint 'Koji is offline or his last report is stale. The sprint will check his bank after login.' }
if ($problems -gt 0) { Stop-Sprint "$problems thing(s) missing (above); nothing was started" }
if (-not $Go) { Write-Sprint 'Preflight complete. No changes made. -Go resets Koji and deletes and recreates Wren and Qwinnie.'; exit 0 }
if (Test-Path -LiteralPath $OutDir) { Stop-Sprint "$OutDir exists: a sprint writes a folder of its own" }

# --- the environment of every dotnet process (CLAUDE.md, "Machine safety") ---
$env:LIFESTONE_SERVER_RUNTIME = $runtime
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
$setup = Join-Path $serverRoot 'setup-server.ps1'
Import-Module (Join-Path $serverRoot 'lib/LifestoneServer.psm1') -Force -DisableNameChecking
$cfg = Get-LsConfig
if ($cfg.Runtime -ne $runtime) { Stop-Sprint 'Server configuration resolved a different runtime.' }
if ((Get-SprintBackendAction (Get-LsBackendState $cfg)) -eq 'setup') {
    Invoke-SprintCommand 'server setup' $pwshExe @('-NoProfile', '-File', $setup, '-ModSource', (Join-Path $repoRoot 'server/mod'))
} else { Write-Sprint 'Main backend is ready. Setup skipped.' }
if ((Find-LifestoneServerRuntime -RepoRoot $repoRoot) -ne $runtime) { Stop-Sprint 'Client and server runtime paths disagree.' }

# --- 3. accounts (names only; no password is read out) ---
foreach ($account in @('qwinnie', 'buffbot', 'wren')) {
    $keys = @(Get-LsSecretsAccounts (Get-LsSecrets $cfg) | ForEach-Object { $_.Key })
    if ($keys -contains $account) { Write-Sprint "account ${account}: already there"; continue }
    Invoke-SprintCommand "account $account" $pwshExe @('-NoProfile', '-File', $setup, '-AddAccount', $account)
    $after = @(Get-LsSecretsAccounts (Get-LsSecrets $cfg) | ForEach-Object { $_.Key })
    if ($after -notcontains $account) { Stop-Sprint "account $account was not added to the server's secrets" }
}

# --- 4. build ---
Invoke-SprintCommand 'build' (Join-Path $dotnetRoot (Get-LifestoneExe)) @('build', 'Lifestone.slnx', '--disable-build-servers')

Import-Module (Join-Path $PSScriptRoot 'lib/BuildStamp.psm1') -Force -DisableNameChecking
foreach ($target in 'game','headless') {
    $stamp = Test-LifestoneBuildStamp -RepoRoot $repoRoot -Target $target
    if (!$stamp.Ok) { Stop-Sprint $stamp.Refusal }
    Write-Sprint $stamp.Line
}

# --- 5. server ---
$state = Get-LsBackendState $cfg
if ((Get-SprintBackendAction $state) -eq 'reuse') { Write-Sprint 'server: already up with the Lifestone mod ready' }
else {
    Invoke-SprintCommand 'server start' $pwshExe @('-NoProfile', '-File', (Join-Path $serverRoot 'start-server.ps1'))
    $state = Get-LsBackendState $cfg
    if ((Get-SprintBackendAction $state) -ne 'reuse') { Stop-Sprint 'the server did not come up with the Lifestone mod ready (server/runtime/logs)' }
}

# Resolve the same world as the client and prepare generated routes before touching the bank or either character.
$world = Find-LifestoneWorldArchive -RepoRoot $repoRoot
$read = Invoke-LsSql -Cfg $cfg -Cnf $cfg.AceCnf -Database 'ace_world' -Sql 'SELECT 1 FROM weenie_properties_string WHERE type = 45 LIMIT 1' -TimeoutSec 30
if ($read.StdOut.Trim() -ne '1') { Stop-Sprint 'No kill-task data was found in ace_world.' }
Write-Sprint "World database and kill tasks readable. Verified $world"
Import-Module (Join-Path $PSScriptRoot 'lib/AutopilotSettings.psm1') -DisableNameChecking
$settings = Read-AutopilotSettingsFile -Path (Join-Path $PSScriptRoot 'templates/Autopilot-Qwinnie.ini')
$dailyMaps = @(Get-AutopilotGeneratedGround -File $settings -DailyOnly)
$climbArguments = Get-SprintClimbArguments -Platform $Platform -TargetLevel $TargetLevel -OutDir $climbDir
if ($dailyMaps.Count) {
    $maps = @(Get-AutopilotGeneratedGround -File $settings)
    Invoke-SprintCommand 'prepare daily maps' $pwshExe @('-NoProfile', '-File', (Join-Path $PSScriptRoot 'grounds-ready.ps1'), '-Her', 'Qwinnie', '-Discover', '-Only', ($maps -join ','))
    Import-Module (Join-Path $PSScriptRoot 'lib/DoraLists.psm1') -DisableNameChecking
    $walkCode = Get-DoraWalkCode -ClientProject (Join-Path $repoRoot 'src/Lifestone.Client/Lifestone.Client.csproj')
    $common = (& git -C $repoRoot rev-parse --path-format=absolute --git-common-dir).Trim()
    $ready = Join-Path (Split-Path -Parent $common) 'cache/auto-ground/ready/Qwinnie'
    foreach ($key in $dailyMaps) {
        Assert-SprintDailyGround -Ready $ready -Key $key -WalkCode $walkCode
        Write-Sprint "Verified daily map $key"
    }
    $climbArguments += @('-GroundsDir', $ready)
}

# --- 6 and 7. Koji ---
Import-Module (Join-Path $PSScriptRoot 'lib/SprintKoji.psm1') -Force -DisableNameChecking
New-Item -ItemType Directory -Path $OutDir | Out-Null
Import-Module (Join-Path $PSScriptRoot 'lib/SprintArchive.psm1') -Force
$archive = Start-SprintArchive $runtime $OutDir 'Qwinnie' $TargetLevel
try {
    $koji = Invoke-SprintKoji -RepoRoot $repoRoot -Desk $desk -OutDir $OutDir
    if ($koji.HasExited) { Stop-Sprint 'Koji exited before the climb.' }
    Write-Sprint "Koji verified on this build (pid $($koji.Id)). Qwinnie's bank is empty and his kit is stocked."

    # --- 8. climb ---
    $file = $pwshExe
    if ($Platform -eq 'macos') { $climbArguments = @('-dimsu', $pwshExe) + $climbArguments; $file = 'caffeinate' }
    $console = Join-Path $OutDir 'climb-console.txt'
    Write-Sprint "climb: started; its console is $console; to end it cleanly create cache/avatar/fresh/stop"
    $env:LIFESTONE_SPRINT_ID = $archive.Id
    $env:LIFESTONE_SPRINT_HISTORY = $archive.Root
    & $file @climbArguments *> $console
    $climbResult = $LASTEXITCODE
} finally {
    Stop-SprintArchive $archive
}
Write-Sprint "climb: ended with exit code $climbResult; Koji is still running (pid in $(Join-Path $OutDir 'koji.pid')) until you stop him"
exit $climbResult

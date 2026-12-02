<#
.SYNOPSIS
    Measures one of Dora's runs: appends its rows to grounds.csv, kinds.csv and retreats.csv in the out folder (docs/session.md section 221).

.DESCRIPTION
    Reads the run folder tools/dora.ps1 wrote (cache/dora/<tag>: dora.log, order-console.txt, game-logs/). The simulator's columns come from tools/fight-sim.ps1 matchup on Dora as she was last
    saved; a name that fits several weenies is resolved by one read-only SELECT on ace_world.landblock_instance for the landblock she started in. Trips from the ground and each retreat's line go
    to notes.md. A run already in grounds.csv is not measured again.

.PARAMETER Run
    The run folder (cache/dora/<tag>).

.PARAMETER Out
    The folder of the CSVs (made when missing).

.PARAMETER NoSim
    Leaves the simulator's columns empty and reads no database.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Run,
    [Parameter(Mandatory)] [string] $Out,
    [switch] $NoSim
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$pwshExe = (Get-Process -Id $PID).Path
Import-Module (Join-Path $PSScriptRoot 'lib/Toolchain.psm1') -Force -DisableNameChecking
Import-Module (Join-Path $PSScriptRoot 'lib/DoraMeasure.psm1') -Force -DisableNameChecking
# The simulator runs below normal priority (CLAUDE.md, "Live runs"): it inherits this process's class.
try { (Get-Process -Id $PID).PriorityClass = 'BelowNormal' } catch { }

if (-not (Test-Path -LiteralPath (Join-Path $Run 'dora.log'))) { Write-Host "[measure] REFUSED: $Run is no run folder of tools/dora.ps1 (no dora.log)"; exit 1 }
New-Item -ItemType Directory -Force -Path $Out | Out-Null
$headers = Get-DoraMeasureHeaders
$groundsCsv = Join-Path $Out 'grounds.csv'
$info = Read-DoraRun -Run $Run
if (-not $info.Ground) { Write-Host "[measure] REFUSED: $Run's dora.log names no hunt (its start line has no 'test=hunt <ground>')"; exit 1 }
if ((Test-Path -LiteralPath $groundsCsv) -and (Select-String -LiteralPath $groundsCsv -SimpleMatch "tag $($info.Tag);" -Quiet)) { Write-Host "[measure] $($info.Tag) is in $groundsCsv already: not measured again"; exit 0 }
if ($info.Game.Count -eq 0) { Write-Host "[measure] note: $Run has no game log (game-logs/lifestone*.log): the ground's row has only the order's numbers" }

$sim = {
    param([string[]] $SimArgs)
    if ($NoSim) { return 'not run (-NoSim)' }
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'; $env:DOTNET_NOLOGO = '1'; $env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'; $env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
    return ((& $pwshExe -NoProfile -File (Join-Path $PSScriptRoot 'fight-sim.ps1') @SimArgs 2>&1) | Out-String)
}
$cfg = $null
$placedOf = {
    param([string] $Landblock, [string[]] $Ids)
    if ($NoSim) { return @() }
    if ($null -eq $script:cfg) {
        $runtime = Find-LifestoneServerRuntime -RepoRoot $repoRoot
        Import-Module (Join-Path (Split-Path -Parent $runtime) 'lib/LifestoneServer.psm1') -Force -DisableNameChecking
        $script:cfg = Get-LsConfig
    }
    # Read-only: the creatures of these weenies placed in the landblock she started in.
    $sql = "SELECT weenie_Class_Id, COUNT(*) FROM landblock_instance WHERE (obj_Cell_Id >> 16) = 0x$Landblock AND weenie_Class_Id IN ($(($Ids | ForEach-Object { [int]$_ }) -join ',')) GROUP BY weenie_Class_Id"
    $read = Invoke-LsSql -Cfg $script:cfg -Cnf $script:cfg.AceCnf -Database 'ace_world' -Sql $sql -AllowFailure -TimeoutSec 60
    Write-Host "[measure] SELECT on ace_world.landblock_instance for 0x$Landblock, weenies $($Ids -join ', '): $(($read.StdOut -split "`r?`n" | Where-Object { $_.Trim() }) -join '; ')"
    return @("$($read.StdOut)" -split "`r?`n" | Where-Object { $_.Trim() })
}

$ground = Get-DoraGroundRow $info
$kinds = @(Get-DoraKindRows -Run $info -Sim $sim -PlacedOf $placedOf)
$retreats = @(Get-DoraRetreatRows -Run $info -Sim $sim -PlacedOf $placedOf)
Add-DoraCsvRows -Path (Join-Path $Out 'kinds.csv') -Header $headers.Kinds -Rows $kinds
Add-DoraCsvRows -Path (Join-Path $Out 'retreats.csv') -Header $headers.Retreats -Rows $retreats
Add-DoraCsvRows -Path $groundsCsv -Header $headers.Grounds -Rows @($ground)

$notes = @()
foreach ($l in (Get-DoraTripLines $info)) { $notes += "- $($info.Tag) trip: $($l.At.ToString('HH:mm:ss')) $($l.Text.Substring(0, [Math]::Min(300, $l.Text.Length)))" }
foreach ($r in $retreats) { $notes += "- $($info.Tag) $($r.what) at $($r.time_utc): health $($r.health_at), $($r.attackers)" }
if ($notes.Count -gt 0) { Add-Content -LiteralPath (Join-Path $Out 'notes.md') -Value $notes -Encoding utf8 }
Write-Host "[measure] $($info.Tag): $($info.Ground) kills=$($ground.kills) xp_gained=$($ground.xp_gained) fight_s=$($ground.fight_s) ended=$($ground.ended):$($ground.why_ended); $($kinds.Count) kind row(s), $($retreats.Count) retreat row(s) into $Out"
exit 0

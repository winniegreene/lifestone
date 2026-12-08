<#
.SYNOPSIS
    Joins several of Dora's batches' measures into one set, and writes where live play missed the simulator (docs/session.md section 221, "The join").

.DESCRIPTION
    Each -In folder is a batch's out folder (tools/dora-batch.ps1 -Out) with the measure's grounds.csv, kinds.csv, packs.csv and retreats.csv. Their rows are joined under the one header they share
    and written to -Out; a header that differs is refused by name. misses.md lists each kind with at least 20 kills one at a time whose live seconds a kill or damage taken a second miss the
    simulator's beyond the bar (10 % and 15 % of live; m6-plan.md D146, ruling 8); each pack composition with at least 10 engagements timed and cleared whose clear seconds miss fight-sim matchup
    --pack's by more than 10 %, report-only; and each retreat from a pack the simulator gives under 5 % deaths. It reads and writes files only.

      pwsh -File tools/dora-join.ps1 -In cache/dora-batch/pc-level-60,cache/dora-batch/mac-level-60 -Out cache/dora-join/level-60
#>
[CmdletBinding(PositionalBinding = $false)]
param(
    [Parameter(Mandatory)] [string[]] $In,
    [Parameter(Mandatory)] [string] $Out
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

Import-Module (Join-Path $PSScriptRoot 'lib/DoraJoin.psm1') -Force

$folders = @($In | ForEach-Object { $_ -split ',' } | Where-Object { $_ } | ForEach-Object { [IO.Path]::GetFullPath($_) })
foreach ($f in $folders) { if (-not (Test-Path -LiteralPath $f -PathType Container)) { Write-Host "[join] REFUSED: no batch folder $f"; exit 1 } }
$Out = [IO.Path]::GetFullPath($Out)
if ($folders -contains $Out) { Write-Host "[join] REFUSED: -Out $Out is one of the batches joined"; exit 1 }

try { $joined = Join-DoraMeasureFiles -In $folders }
catch { Write-Host "[join] REFUSED: $($_.Exception.Message)"; exit 1 }

New-Item -ItemType Directory -Force -Path $Out | Out-Null
foreach ($name in $joined.Files.Keys) {
    $file = $joined.Files[$name]
    if (-not $file.Header) { continue }
    $text = (@($file.Header) + @($file.Rows)) -join "`n"
    [IO.File]::WriteAllText((Join-Path $Out $name), "$text`n", [Text.UTF8Encoding]::new($false))
    Write-Host "[join] $name`: $($file.Rows.Count) row(s)"
}
[IO.File]::WriteAllText((Join-Path $Out 'misses.md'), (New-DoraMissesText -Joined $joined -In $folders), [Text.UTF8Encoding]::new($false))
foreach ($n in $joined.Notes) { Write-Host "[join] note: $n" }
Write-Host "[join] $(Join-Path $Out 'misses.md')"
exit 0

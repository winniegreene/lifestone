<#
.SYNOPSIS
    The ratchet's score: how many duplicated decision lines are left, against a starting commit.

.DESCRIPTION
    Reads the ceilings the ratchet holds (tests/Lifestone.Client.Tests/Repository/engine-ratchets.json) at -Base and at -Head, and the
    count of rule switches still outside the settings file (PinnedRulesNotYetInTheFile in PlaySwitchRepositoryTests.cs). Prints:
      - decider lines (the lines that decide a question a second time) and ask lines (the lines that ask the one owner), each at both commits;
      - the lines closed (a concern whose count fell) and the lines newly counted (a concern that rose or is new: a read that was not
        counted before), so a fold that exposes hidden reads is not hidden by its own total;
      - each concern that changed, and the rule switches outside the settings file.
    Reads only git objects and files; changes nothing.

.PARAMETER Base
    The commit the effort started from (default f2534d8b3, master on 2026-12-14, before the first settings batch).

.PARAMETER Head
    The commit to score (default HEAD).
#>
[CmdletBinding()]
param(
    [string] $Base = 'f2534d8b3',
    [string] $Head = 'HEAD'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$pins = 'tests/Lifestone.Client.Tests/Repository/engine-ratchets.json'
$switches = 'tests/Lifestone.Client.Tests/Repository/PlaySwitchRepositoryTests.cs'

function Get-Blob([string] $Rev, [string] $Path) {
    $text = & git -C $repoRoot show "${Rev}:$Path" 2>$null
    if ($LASTEXITCODE -ne 0) { return $null }
    return ($text -join "`n")
}

function Get-Score([string] $Rev) {
    $json = Get-Blob $Rev $pins
    if (-not $json) { throw "no $pins at $Rev" }
    $table = $json | ConvertFrom-Json -AsHashtable
    $decides = @{}; $asks = @{}
    foreach ($k in $table.Keys) {
        $sum = 0; foreach ($v in $table[$k].Values) { $sum += [int]$v }
        if ($k.EndsWith('.asks', [StringComparison]::Ordinal)) { $asks[$k.Substring(0, $k.Length - 5)] = $sum } else { $decides[$k] = $sum }
    }
    $cs = Get-Blob $Rev $switches
    $outside = $null
    if ($cs -and $cs -match 'PinnedRulesNotYetInTheFile\s*=\s*(\d+)') { $outside = [int]$Matches[1] }
    [pscustomobject]@{ Rev = $Rev; Decides = $decides; Asks = $asks; Outside = $outside }
}

$a = Get-Score $Base
$b = Get-Score $Head
$sum = { param($h) $t = 0; foreach ($v in $h.Values) { $t += $v }; $t }

$closed = 0; $opened = 0; $changed = @()
foreach ($k in (@($a.Decides.Keys) + @($b.Decides.Keys) | Sort-Object -Unique)) {
    $x = if ($a.Decides.ContainsKey($k)) { $a.Decides[$k] } else { 0 }
    $y = if ($b.Decides.ContainsKey($k)) { $b.Decides[$k] } else { 0 }
    if ($x -eq $y) { continue }
    $changed += "{0}: {1} -> {2}" -f $k, $x, $y
    if ($y -lt $x) { $closed += $x - $y } else { $opened += $y - $x }
}

Write-Host ("decider lines: {0} at {1}, {2} at {3}" -f (& $sum $a.Decides), $a.Rev, (& $sum $b.Decides), $b.Rev)
Write-Host ("ask lines:     {0} at {1}, {2} at {3}" -f (& $sum $a.Asks), $a.Rev, (& $sum $b.Asks), $b.Rev)
Write-Host ("lines closed:  {0}; lines newly counted: {1}" -f $closed, $opened)
if ($null -ne $a.Outside -or $null -ne $b.Outside) {
    $was = if ($null -eq $a.Outside) { 'n/a (no lock yet)' } else { $a.Outside }
    Write-Host ("rule switches outside her settings file (the lock's pin): {0} at {1}, {2} at {3}" -f $was, $a.Rev, $b.Outside, $b.Rev)
}
Write-Host 'changed concerns:'
$changed | ForEach-Object { Write-Host "  $_" }

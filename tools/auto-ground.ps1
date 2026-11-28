<#
.SYNOPSIS
    Works out a hunting ground for one dungeon and one character, with no hand mapping, and proves its walks on the
    dats (docs/session.md section 217).

.DESCRIPTION
    Reads the character's latest dungeon-fit run (tools\dungeon-fit.ps1: her fight numbers, the packs and the ranking)
    and runs, offline:

      1. the generator (AutoGroundRunTests): the profile, its travel overlay and a first proof;
      2. the walk proof (AutoGroundWalkTests): a body on the dats runs the dungeon's walk and the way in, and the
         proof is written again with what arrived. When a walk between two portals of a searched way in does not
         arrive, steps 1 and 2 run again with that walk refused, so the generator takes its next-best chain: at
         most -WayInChains chains in all;
      3. the picture (the world walk's tours verb): <ground key>.svg, the dungeon's map with the ground's walk and
         the cells its pack rule cut (docs/dungeon-maps.md, "The walk on the picture").

    It prints where the files went and whether a run may hunt the ground. Nothing here starts a server, opens a
    socket or writes a database. It runs at BelowNormal priority.

    The files go to <main checkout>\cache\auto-ground\<character>\<cache key>\<ground key>\. The cache key is made of
    the dungeon-fit run's key, the maps' key, her level and a hash of the generator's sources. Pass the folder above
    the ground's to the game as --autopilot-grounds-dir.

.PARAMETER Her
    The character, as tools\dungeon-fit.ps1 -Her names her.

.PARAMETER Dungeon
    The dungeon: its map key (colossus-foundry-portal-5457) or its landblock (5457 or 0x5457).

.PARAMETER Level
    The level of the dungeon-fit run to read. Default: the level of her newest run.

.PARAMETER HomeLandblock
    The landblock of her home lifestone. Default 0xA9B4, Holtburg's (the hand profiles' home).

.PARAMETER Kit
    A ground whose kit sections she carries (its home, vendors, spell plan, components and supplies), copied into the
    profile. The plan's element and the Prismatic Taper's line are then worked out for the dungeon from her run
    (docs/session.md section 217.1). Without it the kit is not written, and the ground is refused by name
    (TODO(auto-ground-kit)).

.PARAMETER WayInChains
    The most chains of portals tried for the way in, the first included. Default 3: each try is a whole
    generation and walk proof, and a dungeon whose three best ways all fail stays refused by name.

.EXAMPLE
    pwsh -File tools\auto-ground.ps1 -Her Qwinnie -Dungeon 5457 -Kit tusker-armory
#>
param(
    [Parameter(Mandatory)][string]$Her,
    [Parameter(Mandatory)][string]$Dungeon,
    [int]$Level,
    [string]$HomeLandblock = '0xA9B4',
    [string]$Kit,
    [ValidateRange(1, 10)][int]$WayInChains = 3,
    [string]$DotnetRoot
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

Import-Module (Join-Path $PSScriptRoot 'lib\Toolchain.psm1') -Force
$DotnetRoot = Find-LifestoneDotnetRoot -DotnetRoot $DotnetRoot
$env:DOTNET_ROOT = $DotnetRoot
$env:PATH = "$DotnetRoot;$env:PATH"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$dotnet = Join-Path $DotnetRoot 'dotnet.exe'

# BelowNormal beside a live run (the children inherit it).
try { [System.Diagnostics.Process]::GetCurrentProcess().PriorityClass = 'BelowNormal' } catch { Write-Warning "could not lower this process's priority: $_" }

$checkout = Split-Path -Parent $PSScriptRoot
$common = (& git -C $checkout rev-parse --path-format=absolute --git-common-dir).Trim()
$main = Split-Path -Parent $common
function Say([string]$text) { Write-Host "[auto-ground] $text" }

# Her newest dungeon-fit run at the level asked: the folder with a manifest.json, newest finished first.
$runs = Join-Path $main "cache\dungeon-fit\runs\$Her"
if (-not (Test-Path $runs)) { throw "no dungeon-fit run of '$Her' under cache\dungeon-fit\runs: run tools\dungeon-fit.ps1 -Her $Her first" }
$manifests = @(Get-ChildItem $runs -Recurse -Filter manifest.json | Where-Object { $_.Directory.Name -match '^level-\d+$' } | ForEach-Object {
        $m = Get-Content $_.FullName -Raw | ConvertFrom-Json
        [pscustomobject]@{ Folder = $_.Directory.FullName; Level = [int]$m.level; Finished = [datetime]$m.finished_utc; Maps = [string]$m.maps }
    } | Where-Object { -not $Level -or $_.Level -eq $Level } | Sort-Object Finished -Descending)
if ($manifests.Count -eq 0) { throw "no dungeon-fit run of '$Her'$(if ($Level) { " at level $Level" }) has a manifest.json: run tools\dungeon-fit.ps1 -Her $Her$(if ($Level) { " -Level $Level" })" }
$fit = $manifests[0]
Say "her run: $($fit.Folder.Substring($main.Length + 1)) (level $($fit.Level), finished $($fit.Finished.ToUniversalTime().ToString('u')))"

# The dungeon's arrival cell, from the run's maps catalogue.
$index = Get-Content (Join-Path $fit.Maps 'index.json') -Raw | ConvertFrom-Json
$want = $Dungeon.Trim()
$block = if ($want -match '^(0x)?([0-9A-Fa-f]{4})$') { $Matches[2].ToUpperInvariant() } else { $null }
$found = @($index | Where-Object { $_.id -eq $want -or ($block -and $_.landblock -eq $block) })
if ($found.Count -eq 0) { throw "no dungeon map '$Dungeon' in $($fit.Maps)\index.json (a map key such as colossus-foundry-portal-5457, or a landblock such as 5457)" }
if ($found.Count -gt 1) { throw "'$Dungeon' names $($found.Count) dungeon maps ($(($found | ForEach-Object id) -join ', ')): name one by its key" }
$map = $found[0]
Say "the dungeon: $($map.name) ($($map.id)), arrival 0x$($map.arrival)"

$env:LIFESTONE_AUTO_GROUND = "0x$($map.arrival),$HomeLandblock,$Kit"
$env:LIFESTONE_AUTO_GROUND_FIT = $fit.Folder.Substring($main.Length + 1).Replace('\', '/')
$tests = Join-Path $checkout 'tests\Lifestone.Client.Tests\Lifestone.Client.Tests.csproj'

Say 'building the tool'
& $dotnet build $tests --disable-build-servers -v q | Where-Object { $_ -match ' error |Build succeeded' } | ForEach-Object { Say $_ }
if ($LASTEXITCODE -ne 0) { throw 'the build failed' }

# The walks the way-in walk proof refuses go to this file, and the generator's next run takes a chain without them.
$refused = Join-Path $main ("cache\auto-ground\way-in-refused-{0}.json" -f $map.landblock.ToLowerInvariant())
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $refused) | Out-Null
if (Test-Path $refused) { Remove-Item $refused }
$env:LIFESTONE_AUTO_GROUND_REFUSED = $refused
for ($chain = 1; $chain -le $WayInChains; $chain++) {
    $before = if (Test-Path $refused) { (Get-Item $refused).Length } else { 0 }
    foreach ($step in @(@('the generator', 'FullyQualifiedName~AutoGroundRunTests'), @('the walk proof', 'FullyQualifiedName~AutoGroundWalkTests.A_body_runs_the_generated'))) {
        Say "running $($step[0])$(if ($chain -gt 1) { " (way in, chain $chain of at most $WayInChains)" })"
        $clock = [System.Diagnostics.Stopwatch]::StartNew()
        & $dotnet test $tests --disable-build-servers --no-build --filter $step[1] | Where-Object { $_ -match 'Passed!|Failed!|Error Message|Skipped ' } | ForEach-Object { Say $_.Trim() }
        Say ("  {0} took {1:0} s" -f $step[0], $clock.Elapsed.TotalSeconds)
        if ($LASTEXITCODE -ne 0) { Say "$($step[0]) did not pass; the ground stays refused" }
    }
    $after = if (Test-Path $refused) { (Get-Item $refused).Length } else { 0 }
    if ($after -eq $before) { break }
    if ($chain -lt $WayInChains) { Say 'the walk proof refused a walk of the way in: the next-best chain is tried' }
    else { Say "the walk proof refused a walk of each of the $WayInChains chains tried: the way in stays refused" }
}

$pointer = Join-Path $main ("cache\auto-ground\last-{0}.txt" -f $map.landblock.ToLowerInvariant())
if (-not (Test-Path $pointer)) { throw 'the generator wrote no ground' }
$folder = (Get-Content $pointer -Raw).Trim()
$key = Split-Path -Leaf $folder
$proof = Get-Content (Join-Path $folder "$key.proof.json") -Raw | ConvertFrom-Json

# The picture: the run's own map of the dungeon with the ground's walk over it, the cut cells from <key>.cuts.json,
# drawn by the world walk's tours verb after the walk proof, so it shows the profile as the proof left it.
Say 'drawing the walk'
$walkProject = Join-Path $checkout 'src\Lifestone.WorldWalk\Lifestone.WorldWalk.csproj'
& $dotnet build $walkProject --disable-build-servers -v q | Where-Object { $_ -match ' error |Build succeeded' } | ForEach-Object { Say $_ }
if ($LASTEXITCODE -ne 0) { throw 'the world walk did not build' }
$walkDll = Get-ChildItem (Join-Path $checkout 'src\Lifestone.WorldWalk\bin\Debug') -Recurse -Filter Lifestone.WorldWalk.dll | Sort-Object LastWriteTime -Descending | Select-Object -First 1
$picture = Join-Path $folder "$key.svg"
if (Test-Path $picture) { Remove-Item $picture }
& $dotnet $walkDll.FullName tours "--out=$($fit.Maps)" "--tours-ground=$folder" "--kills=$(Join-Path (Split-Path -Parent $fit.Folder) 'kills.json')" "--dat-dir=$(Join-Path $main 'client')" | ForEach-Object { Say "  $_" }
if ($LASTEXITCODE -ne 0 -or -not (Test-Path $picture)) { Say "the picture was not drawn (the tours verb's exit code $LASTEXITCODE)" }

Say "the ground: $($folder.Substring($main.Length + 1))"
Say "  $key.json (the profile), $key.travel.json (the way in), $key.proof.json, $key.txt (what was derived), $key.cuts.json (what the pack rule cut), $key.walk.txt (every leg)$(if (Test-Path $picture) { ", $key.svg (the walk on the dungeon's map)" })"
if (@($proof.refusals).Count -eq 0) {
    Say "a run may hunt it: pass --autopilot-grounds-dir=$((Split-Path -Parent $folder).Substring($main.Length + 1).Replace('\', '/')) and order a hunt on $key"
}
else {
    Say 'refused:'
    foreach ($r in $proof.refusals) { Say "  $r" }
}

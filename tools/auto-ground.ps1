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

    Every rating the generator makes reads one sheet: her own as last saved, the one the simulator reads
    (tools\fight-sim.ps1 sheet --her, written to cache\auto-ground\sheets\<character>.sheet.json). Only when her save
    cannot be read does the run's sheet.json stand in, said by a warning. The run's level-N folder may hold another
    level's sheet (its manifest's sheet_level), so both levels are printed.

    It prints where the files went and whether a run may hunt the ground. Nothing here starts a server, opens a
    socket or writes a database. It runs at BelowNormal priority.

    The files go to <main checkout>\cache\auto-ground\<character>\<cache key>\<ground key>\. The cache key is made of
    the dungeon-fit run's key, the maps' key, her level and a hash of the generator's sources. Pass the folder above
    the ground's to the game as --autopilot-grounds-dir.

    Each proof names the walk code that made it (a hash of the sources its walks run, set at the build). A game built
    from other walk code refuses the proof by name (stale-walk-proof) and says this command again: run it from the
    checkout the game is built from, or re-prove it (-Reprove).

    With -Reprove, only the walk proofs run again (docs/session.md section 217.4, "Re-proving"): each ground of the folder
    whose proof is stale is walked on this checkout's walk code and its <ground key>.proof.json written again. The
    profile, the ranking, the overlay and the picture are not made again, and nothing but the proofs is written.

.PARAMETER Her
    The character, as tools\dungeon-fit.ps1 -Her names her. Not with -Reprove.

.PARAMETER Reprove
    In place of -Dungeon, -Place and -Join: a folder of generated grounds (cache\auto-ground\<character>\<cache key>, or
    one ground's folder). Each ground whose proof was made by other walk code, whose profile is the text its proof was
    made for and whose overlay stands beside it is walked again, and its proof written with this checkout's walk code,
    the generation's refusals and what the walks did now. A ground whose profile changed is not walked: the line names
    the command that makes it again. One line a ground (stale or not, whether it stands now, the seconds) and a summary.
    The land graph is -LandGraph, or else the one the proofs' own commands name when they all name one.

.PARAMETER Dungeon
    For a ground: the dungeon: its map key (colossus-foundry-portal-5457) or its landblock (5457 or 0x5457).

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

.PARAMETER Place
    In place of -Dungeon: makes a quest place of this key (docs/session.md section 217.8), a travel-only overlay with no hunting
    profile: the way to its goals by the same search, then its walk proof. The files go to <main checkout>\cache\auto-ground\places\<key>\.
    Every other place of that folder is read first, so a place starts from the places made before it.

.PARAMETER Landblock
    With -Place: the goal is the one arrival a placed portal gives this landblock (a dungeon's). Without -Cell.

.PARAMETER Cell
    With -Place: the goals' cells in walk order (0x5D48016B), each with its -Point.

.PARAMETER Point
    With -Place: the goals' points, "x,y,z" each, in the cells' order.

.PARAMETER Rating
    Her numbers for the targets, the pack cuts and the kit come from the rating on her sheet (docs/rating.md); the run's
    kills.json and packs.json are not read. Without it they are the simulator's, as before.

.PARAMETER Name
    With -Place: the place's name. Default: the key.

.PARAMETER From
    With -Place: where the way starts, "0xCELL@x,y,z" (an arrival no portal chain reaches, such as a summoned portal's drop). Default: the
    travel file's start lifestone. With -Join: where the join's walk starts, in the place it leaves.

.PARAMETER Join
    In place of -Place: makes a walk-only join of this key (docs/session.md section 217.8, "Joins"): a travel edge with no portal from the
    place that holds -From to the place that holds -To, proved by the same walk proof as a place. -Cell and -Point name the proof's goals
    after the trip (default: the join's end), so the proof can walk on through the next portal. The files go to the places' folder.

.PARAMETER To
    With -Join: the join's end, "0xCELL@x,y,z", in the place it leads to: the point the hop walks to.

.PARAMETER OutDir
    For a ground: the folder the ground, its pointer file (last-<landblock>.txt) and its refused walks file go to, in place of
    <main checkout>\cache\auto-ground; relative to the main checkout. The folder below it is <character>\<cache key>\<ground key>,
    as there.

.PARAMETER LandGraph
    The world routes file the walks plan by (the world walk's graph verb; docs/wayfinding.md, "The land graph"), as a run's
    --autopilot-land-graph: a walk whose way round leaves the tiles round her then arrives, and a run uses the proof only
    with the same option. The way in's search reads it too: a surface walk the land joins no way on foot for is taken out
    before any walk proof (docs/session.md section 217.1).

.PARAMETER PlateCrossing
    off (the default) or priced. With priced, the dungeon's walk proof prices each pressure plate on her sheet and may walk over a plate it can neither go round nor jump when its worst touch on her
    is small, as a run with --plate-crossing=priced does (docs/session.md section 217.4, "Plate crossings"). A proof that
    crossed a plate names it, and a run without that option refuses the ground. A re-prove reads no sheet, so it leaves
    every plate a wall: make such a ground again with this switch.

.PARAMETER ExitPortalCells
    no-go (the default) or clearance. With clearance, an exit portal's cell is not closed: it and the cells the arrival
    reaches only through it stay walkable, and the walk keeps off the portal by the pilot's portal clearance, as a run
    with --exit-portal-cells=clearance expects (docs/session.md section 217.1, "Exit portals' cells").

.PARAMETER WayInCreatures
    On unless -NoWayInCreatures (the owner, 2026-12-14); a -Place or -Join walk is not judged. The way in's surface walks
    are judged by the outdoor creatures near their routes (docs/session.md
    section 217.1, "Creatures on the way in"): the groups the world's encounters and outdoor generators may keep there,
    rated on her sheet. A walk whose route enters the wake of a group she loses to is
    taken out and the next-best chain searched; the walk proof judges the body's own path against the same discs
    (<ground key>.creatures.json). The ground goes to a folder of its own (way_in_creatures in its cache key).

.EXAMPLE
    pwsh -File tools\auto-ground.ps1 -Her Qwinnie -Dungeon 5457 -Kit tusker-armory

.EXAMPLE
    pwsh -File tools\auto-ground.ps1 -Her Qwinnie -Place temple-of-forgetfulness -Cell 0x5D480192 -Point "40.5,4.4,18"

.EXAMPLE
    pwsh -File tools\auto-ground.ps1 -Her Qwinnie -Join join-foundry-crater -From "0xB4EE001A@92.422,45.823,47.192" -To "0xB9F0001A@88.75,44.66,93.68" -LandGraph cache\world-walk\lady-graph\world-routes.bin
#>
param(
    [string]$Her,
    [string]$Reprove,
    [string]$Dungeon,
    [string]$Place,
    [string]$Landblock,
    [string[]]$Cell = @(),
    [string[]]$Point = @(),
    [string]$Name,
    [string]$From,
    [string]$Join,
    [string]$To,
    [int]$Level,
    [string]$HomeLandblock = '0xA9B4',
    [string]$Kit,
    [ValidateRange(1, 10)][int]$WayInChains = 3,
    [string]$LandGraph,
    [string]$OutDir,
    [switch]$Rating,
    [ValidateSet('off', 'priced')][string]$PlateCrossing = 'off',
    [ValidateSet('no-go', 'clearance')][string]$ExitPortalCells = 'no-go',
    [switch]$WayInCreatures,
    [switch]$NoWayInCreatures,
    [string]$DotnetRoot
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

Import-Module (Join-Path $PSScriptRoot 'lib\Toolchain.psm1') -Force
$DotnetRoot = Find-LifestoneDotnetRoot -DotnetRoot $DotnetRoot
$env:DOTNET_ROOT = $DotnetRoot
$env:PATH = "$DotnetRoot$([IO.Path]::PathSeparator)$env:PATH"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$dotnet = Join-Path $DotnetRoot (Get-LifestoneExe)

# BelowNormal beside a live run (the children inherit it).
try { [System.Diagnostics.Process]::GetCurrentProcess().PriorityClass = 'BelowNormal' } catch { Write-Warning "could not lower this process's priority: $_" }

$checkout = Split-Path -Parent $PSScriptRoot
$common = (& git -C $checkout rev-parse --path-format=absolute --git-common-dir).Trim()
$main = Split-Path -Parent $common
function Say([string]$text) { Write-Host "[auto-ground] $text" }

if ($Reprove) {
    # --- Re-prove: the walk proofs alone, on the grounds already made ----------------------------------------------------
    foreach ($other in 'Her', 'Dungeon', 'Place', 'Join', 'Kit', 'Level', 'Rating', 'WayInCreatures', 'NoWayInCreatures') { if ($PSBoundParameters.ContainsKey($other)) { throw "-Reprove takes no -${other}: the grounds' own proofs say what they were made from" } }
    if (-not (Test-Path $Reprove -PathType Container)) { throw "-Reprove: no folder '$Reprove'" }
    $folder = (Resolve-Path $Reprove).Path
    if (-not $LandGraph) {
        # The land graph the proofs' own commands named, when they all name one (a proof records only its tile version).
        # A proof made before the field existed has no made_by: read it as a property that may be missing.
        $named = @(Get-ChildItem $folder -Recurse -Filter '*.proof.json' | ForEach-Object { $p = (Get-Content $_.FullName -Raw | ConvertFrom-Json).PSObject.Properties['made_by']; if ($p) { [string]$p.Value } } |
                Where-Object { $_ -match '-LandGraph ("[^"]+"|\S+)' } | ForEach-Object { ([regex]::Match($_, '-LandGraph ("[^"]+"|\S+)')).Groups[1].Value.Trim('"') } | Sort-Object -Unique)
        if ($named.Count -eq 1) { $LandGraph = $named[0]; Say "the land graph the proofs' commands name: $LandGraph" }
        elseif ($named.Count -gt 1) { Say "the proofs' commands name $($named.Count) land graphs ($($named -join ', ')): pass -LandGraph; a ground whose walks went by one is not re-proved without it" }
    }
    if ($LandGraph) {
        $landFile = if ([System.IO.Path]::IsPathRooted($LandGraph)) { $LandGraph } else { Join-Path $main $LandGraph }
        if (-not (Test-Path $landFile -PathType Leaf)) { throw "-LandGraph: no file '$LandGraph': build it with the world walk's graph verb (docs/world-walk.md)" }
        $env:LIFESTONE_AUTO_GROUND_LAND_GRAPH = (Resolve-Path $landFile).Path
    }
    else { $env:LIFESTONE_AUTO_GROUND_LAND_GRAPH = '' }
    $env:LIFESTONE_AUTO_GROUND_REPROVE = $folder
    $env:LIFESTONE_AUTO_GROUND_PLATE_CROSSING = $PlateCrossing
    $env:LIFESTONE_AUTO_GROUND_FIT = ''  # a re-prove reads no sheet, so no plate is priced
    $env:LIFESTONE_AUTO_GROUND_SHEET = ''
    $env:LIFESTONE_AUTO_GROUND_REFUSED = ''  # a re-prove hands no refused walk to a generator
    $env:LIFESTONE_AUTO_GROUND_WAY_IN_CREATURES = ''  # a re-prove judges the discs a ground's own .creatures.json holds
    $env:LIFESTONE_AUTO_GROUND = ''
    $env:LIFESTONE_AUTO_GROUND_COMMAND = ''
    $tests = Join-Path $checkout 'tests\Lifestone.Client.Tests\Lifestone.Client.Tests.csproj'
    Say "re-proving the grounds under $folder"
    Say 'building the tool'
    & $dotnet build $tests --disable-build-servers -v q | Where-Object { $_ -match ' error |Build succeeded' } | ForEach-Object { Say $_ }
    if ($LASTEXITCODE -ne 0) { throw 'the build failed' }
    $clock = [System.Diagnostics.Stopwatch]::StartNew()
    & $dotnet test $tests --disable-build-servers --no-build --filter 'FullyQualifiedName~AutoGroundWalkTests.Reprove_the_grounds_of_the_named_folder' --logger 'console;verbosity=detailed' |
        Where-Object { $_ -match '^\s*reprove: |Failed!|Error Message|Skipped ' } | ForEach-Object { Say ($_.Trim() -replace '^reprove: ', '') }
    $failed = $LASTEXITCODE
    Say ("the re-prove took {0:0} s, the tool's start included" -f $clock.Elapsed.TotalSeconds)
    if ($failed -ne 0) { throw "the re-prove did not finish (dotnet test's exit code $failed)" }
    return
}
if (-not $Her) { throw 'name -Her (the character), or -Reprove (a folder of grounds made already)' }

# This command as it was given: each proof keeps it, and a proof refused as stale says it (docs/session.md section 217.4).
$given = foreach ($p in $PSBoundParameters.GetEnumerator() | Where-Object Key -ne 'DotnetRoot' | Sort-Object Key) {
    if ($p.Value -is [switch]) { if ($p.Value) { "-$($p.Key)" } }
    else { "-$($p.Key) " + ((@($p.Value) | ForEach-Object { if ("$_" -match '[\s,;@]') { "`"$_`"" } else { "$_" } }) -join ',') }
}
$env:LIFESTONE_AUTO_GROUND_COMMAND = "pwsh -File tools\auto-ground.ps1 $($given -join ' ')"

# The land graph the walk proofs plan by, as --autopilot-land-graph gives it to a run; the proof's loader refuses a stale one by name.
if ($LandGraph) {
    $landFile = if ([System.IO.Path]::IsPathRooted($LandGraph)) { $LandGraph } else { Join-Path $main $LandGraph }
    if (-not (Test-Path $landFile -PathType Leaf)) { throw "-LandGraph: no file '$LandGraph': build it with the world walk's graph verb (docs/world-walk.md)" }
    $env:LIFESTONE_AUTO_GROUND_LAND_GRAPH = (Resolve-Path $landFile).Path
    Say "the walks plan by the land graph $($env:LIFESTONE_AUTO_GROUND_LAND_GRAPH)"
}
else { $env:LIFESTONE_AUTO_GROUND_LAND_GRAPH = '' }

# Her newest dungeon-fit run at the level asked: the folder with a manifest.json, newest finished first.
$safeName = $Her -replace '[^A-Za-z0-9_-]', '_'
$runs = Join-Path $main "cache\dungeon-fit\runs\$safeName"
if (-not (Test-Path $runs)) { throw "no dungeon-fit run of '$Her' under cache\dungeon-fit\runs: run tools\dungeon-fit.ps1 -Her $Her first" }
$manifests = @(Get-ChildItem $runs -Recurse -Filter manifest.json | Where-Object { $_.Directory.Name -match '^level-\d+$' } | ForEach-Object {
        $m = Get-Content $_.FullName -Raw | ConvertFrom-Json
        $sheetLevel = if ($m.PSObject.Properties['sheet_level']) { [int]$m.sheet_level } else { [int]$m.level }
        [pscustomobject]@{ Folder = $_.Directory.FullName; Level = [int]$m.level; SheetLevel = $sheetLevel; Finished = [datetime]$m.finished_utc; Maps = [string]$m.maps }
    } | Where-Object { -not $Level -or $_.Level -eq $Level } | Sort-Object Finished -Descending)
if ($manifests.Count -eq 0) { throw "no dungeon-fit run of '$Her'$(if ($Level) { " at level $Level" }) has a manifest.json: run tools\dungeon-fit.ps1 -Her $Her$(if ($Level) { " -Level $Level" })" }
$fit = $manifests[0]
Say "her run: $($fit.Folder.Substring($main.Length + 1)) (ranked at level $($fit.Level) on a level-$($fit.SheetLevel) sheet, finished $($fit.Finished.ToUniversalTime().ToString('u')))"

# Her own sheet as last saved, the one the simulator reads: every rating of the generator reads it (LIFESTONE_AUTO_GROUND_SHEET). The run's sheet.json stands in only when her save cannot be read.
$sheetFile = Join-Path $main "cache\auto-ground\sheets\$Her.sheet.json"
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $sheetFile) | Out-Null
if (Test-Path $sheetFile) { Remove-Item $sheetFile }
$sheetOut = & pwsh -NoProfile -File (Join-Path $checkout 'tools\fight-sim.ps1') sheet --her $Her --sheet-file $sheetFile 2>&1
if ($LASTEXITCODE -eq 0 -and (Test-Path $sheetFile)) {
    $env:LIFESTONE_AUTO_GROUND_SHEET = $sheetFile
    Say "her sheet: $($sheetFile.Substring($main.Length + 1)), level $((Get-Content $sheetFile -Raw | ConvertFrom-Json).level) (fight-sim sheet --her ${Her}: her save as last saved)"
}
else {
    $env:LIFESTONE_AUTO_GROUND_SHEET = ''
    $sheetOut | Select-Object -Last 5 | ForEach-Object { Say "  $_" }
    Write-Warning "her save could not be read (fight-sim sheet --her $Her): the run's level-$($fit.SheetLevel) sheet.json is rated in its place"
}

if ($Join) {
    if ($Place) { throw 'name -Place (a place) or -Join (a join), not both' }
    if (-not $From -or -not $To) { throw '-Join needs -From (where its walk starts) and -To (its end)' }
    $Place = $Join
}
elseif ($To) { throw '-To is the end of a -Join' }

if ($Place) {
    # --- A quest place or a join: the request, the generation, the walk proof (at most -WayInChains chains) ----------------------
    if ($Place -notmatch '^[a-z0-9][a-z0-9-]*$') { throw "-Place is a key of lower-case letters, digits and dashes, not '$Place'" }
    if ($WayInCreatures) { throw '-WayInCreatures judges a ground''s way in; a place''s way is not judged by its creatures yet' }
    if ($Cell.Count -ne $Point.Count) { throw "-Cell and -Point name the goals pairwise: $($Cell.Count) cell(s), $($Point.Count) point(s)" }
    if ($Cell.Count -eq 0 -and -not $Landblock -and -not $Join) { throw '-Place needs -Landblock (a dungeon) or -Cell and -Point (the goals)' }
    function Xyz([string]$text) { $v = @($text -split ',' | ForEach-Object { [double]::Parse($_.Trim(), [cultureinfo]::InvariantCulture) }); if ($v.Count -ne 3) { throw "a point is x,y,z, not '$text'" }; return , $v }
    $request = [ordered]@{ key = $Place; name = $(if ($Name) { $Name } else { $Place }); goals = @() }
    for ($i = 0; $i -lt $Cell.Count; $i++) { $request.goals += [ordered]@{ name = "goal $($i + 1)"; cell = $Cell[$i]; point = (Xyz $Point[$i]) } }
    if ($Landblock) { $request.landblock = $Landblock }
    if ($Join) {
        $cellText, $pointText = $To -split '@', 2
        if (-not $pointText) { throw "-To is 0xCELL@x,y,z, not '$To'" }
        $request.join = [ordered]@{ cell = $cellText; point = (Xyz $pointText) }
    }
    if ($From) {
        $cellText, $pointText = $From -split '@', 2
        if (-not $pointText) { throw "-From is 0xCELL@x,y,z, not '$From'" }
        $request.from = [ordered]@{ cell = $cellText; point = (Xyz $pointText) }
    }

    $placeDir = Join-Path $main "cache\auto-ground\places\$Place"
    New-Item -ItemType Directory -Force -Path $placeDir | Out-Null
    $request | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $placeDir 'request.json')
    $env:LIFESTONE_AUTO_PLACE = $placeDir
    $env:LIFESTONE_AUTO_GROUND_FIT = $fit.Folder.Substring($main.Length + 1).Replace('\', '/')
    $tests = Join-Path $checkout 'tests\Lifestone.Client.Tests\Lifestone.Client.Tests.csproj'
    Say 'building the tool'
    & $dotnet build $tests --disable-build-servers -v q | Where-Object { $_ -match ' error |Build succeeded' } | ForEach-Object { Say $_ }
    if ($LASTEXITCODE -ne 0) { throw 'the build failed' }

    $refused = Join-Path $placeDir 'way-in-refused.json'
    if (Test-Path $refused) { Remove-Item $refused }
    $env:LIFESTONE_AUTO_GROUND_REFUSED = $refused
    for ($chain = 1; $chain -le $WayInChains; $chain++) {
        $before = if (Test-Path $refused) { (Get-Item $refused).Length } else { 0 }
        foreach ($step in @(@('the place generator', 'FullyQualifiedName~AutoPlaceRunTests'), @('the place walk proof', 'FullyQualifiedName~AutoGroundWalkTests.A_body_walks_the_generated_place'))) {
            Say "running $($step[0])$(if ($chain -gt 1) { " (chain $chain of at most $WayInChains)" })"
            & $dotnet test $tests --disable-build-servers --no-build --filter $step[1] | Where-Object { $_ -match 'Passed!|Failed!|Error Message|Skipped ' } | ForEach-Object { Say $_.Trim() }
        }
        $after = if (Test-Path $refused) { (Get-Item $refused).Length } else { 0 }
        if ($after -eq $before) { break }
        if ($chain -lt $WayInChains) { Say 'the walk proof refused a walk of the way: the next-best chain is tried' }
    }

    $proof = Get-Content (Join-Path $placeDir "$Place.proof.json") -Raw | ConvertFrom-Json
    Say "the place: $($placeDir.Substring($main.Length + 1)) ($Place.travel.json, $Place.proof.json, $Place.txt, $Place.walk.txt)"
    if (@($proof.refusals).Count -eq 0) { Say "proved: a run reaches it with --autopilot-grounds-dir=cache/auto-ground/places (several folders joined by ';')$(if ($LandGraph) { " and --autopilot-land-graph=$LandGraph" })" }
    else { Say 'refused:'; foreach ($r in $proof.refusals) { Say "  $r" } }
    return
}
if (-not $Dungeon) { throw 'name -Dungeon (a ground) or -Place (a quest place)' }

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
$outRoot = if (-not $OutDir) { Join-Path $main 'cache\auto-ground' } elseif ([System.IO.Path]::IsPathRooted($OutDir)) { $OutDir } else { Join-Path $main $OutDir }
$env:LIFESTONE_AUTO_GROUND_OUT = if ($OutDir) { $outRoot } else { '' }
$env:LIFESTONE_AUTO_GROUND_RATING = if ($Rating) { '1' } else { '' }  # her numbers from the rating on the run's sheet.json: kills.json and packs.json are not read
$env:LIFESTONE_AUTO_GROUND_EXIT_PORTAL_CELLS = $ExitPortalCells  # clearance: an exit portal's cell stays walkable, the walk keeps off the portal by its clearance (--exit-portal-cells)
$env:LIFESTONE_AUTO_GROUND_PLATE_CROSSING = $PlateCrossing  # priced: the walk proof prices each plate on the run's sheet.json and may walk over a cheap one
$env:LIFESTONE_AUTO_GROUND_WAY_IN_CREATURES = if ($NoWayInCreatures) { '' } else { '1' }  # the way in's surface walks judged by the outdoor creatures near their routes, on the run's sheet.json
$env:LIFESTONE_AUTO_GROUND_FIT = $fit.Folder.Substring($main.Length + 1).Replace('\', '/')
$tests = Join-Path $checkout 'tests\Lifestone.Client.Tests\Lifestone.Client.Tests.csproj'

Say 'building the tool'
& $dotnet build $tests --disable-build-servers -v q | Where-Object { $_ -match ' error |Build succeeded' } | ForEach-Object { Say $_ }
if ($LASTEXITCODE -ne 0) { throw 'the build failed' }

# The walks the way-in walk proof refuses go to this file, and the generator's next run takes a chain without them.
$refused = Join-Path $outRoot ("way-in-refused-{0}.json" -f $map.landblock.ToLowerInvariant())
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

$pointer = Join-Path $outRoot ("last-{0}.txt" -f $map.landblock.ToLowerInvariant())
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
    $recallOnly = if ($proof.PSObject.Properties['leave_by_recall']) { " and --leave-by-recall=on (she leaves it only by Lifestone Recall: the plate(s) $(@($proof.leave_by_recall.plates) -join ', ') stop the walk back to its arrival)" } else { '' }
    Say "a run may hunt it: pass --autopilot-grounds-dir=$((Split-Path -Parent $folder).Substring($main.Length + 1).Replace('\', '/'))$recallOnly and order a hunt on $key"
}
else {
    Say 'refused:'
    foreach ($r in $proof.refusals) { Say "  $r" }
}

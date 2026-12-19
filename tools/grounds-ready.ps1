#Requires -Version 7.0
<#
.SYNOPSIS
    Gathers the newest generated ground of each dungeon into one folder a run can load, and brings that folder up to date.

.DESCRIPTION
    tools\auto-ground.ps1 files each ground under a cache key, so a character's newest results stand in many folders. This
    copies the newest one of each dungeon to <main checkout>\cache\auto-ground\ready\<Her>\<ground key>\, the folder the
    game is given (tools\climb.ps1 -GroundsDir ready; docs/session.md section 217.6).

    A dungeon is gathered when its newest result carries no refusal but a walk proof's: a re-prove or a new generation
    may clear that one, and any other refusal stands. A ground already in the folder is left as it is while its source has
    not changed, so its re-proved proof is kept.

    Then the stale walk proofs are run again (tools\auto-ground.ps1 -Reprove). With -Rebuild, each gathered ground whose
    result this checkout's walk code did not make is generated again first, with today's kit: one at a time, and a run that
    is stopped goes on where it was.

    It sends nothing, connects no socket and writes no database. It runs at BelowNormal priority.

.PARAMETER Her
    The character, as tools\auto-ground.ps1 -Her names her.

.PARAMETER Rebuild
    Generate again every gathered ground whose result was made by other walk code.

.PARAMETER Discover
    Prepare missing or stale dungeons in -Only, running one world scan if generation is required.
    The launcher supplies the allowed keys from [Grounds]. The game checks level ranges at departure.

.PARAMETER LandGraph
    The land graph used to generate and re-prove the walks.

.PARAMETER Odds
    With -Rebuild: also generate again each gathered ground whose result has no odds file (<key>.odds.json: the odds at levels 60, 80 and 100 the route reply shows).

.PARAMETER Kit
    With -Rebuild: the hand ground whose kit the new grounds carry.

.PARAMETER Only
    With -Rebuild: rebuild these ground keys alone. A key left out for a refusal is generated again too, since the code that made the refusal may have changed.

.PARAMETER MinFreeGB
    With -Rebuild, on Windows: no ground is begun while less physical memory than this is free, so that a batch does not
    page out a live run. It waits and goes on by itself. Default 2; 0 does not look.

.PARAMETER GatherOnly
    Gather and stop: nothing is built, proved or generated.

.PARAMETER OutDir
    The generator's output root. Default <main checkout>\cache\auto-ground.

.EXAMPLE
    pwsh -File tools\grounds-ready.ps1 -Her Qwinnie

.EXAMPLE
    pwsh -File tools\grounds-ready.ps1 -Her Qwinnie -Rebuild -Kit tusker-armory
#>
param(
    [Parameter(Mandatory)][ValidatePattern('^[A-Za-z0-9 \-]+$')][string] $Her,
    [switch] $Rebuild,
    [switch] $Discover,
    [string] $LandGraph,
    [switch] $Odds,
    [string] $Kit = 'tusker-armory',
    [string[]] $Only = @(),
    [ValidateRange(0, 512)][double] $MinFreeGB = 2,
    [switch] $GatherOnly,
    [string] $OutDir = ''
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
try { [System.Diagnostics.Process]::GetCurrentProcess().PriorityClass = 'BelowNormal' } catch { Write-Warning "could not lower this process's priority: $_" }
Import-Module (Join-Path $PSScriptRoot 'lib/DoraLists.psm1') -Force -DisableNameChecking

$checkout = Split-Path -Parent $PSScriptRoot
$pwshExe = (Get-Process -Id $PID).Path
$Only = @($Only -split ',' | Where-Object { $_ })  # `pwsh -File` hands a comma-separated list over as one string
function Say([string] $text) { Write-Host "[grounds-ready] $text" }

# The generator writes to its own default unless a folder was given, so no proof's command carries this machine's path.
$givenOut = @(if ($OutDir) { '-OutDir', $OutDir })
if (-not $OutDir) {
    $common = (& git -C $checkout rev-parse --path-format=absolute --git-common-dir).Trim()
    $OutDir = Join-Path (Split-Path -Parent $common) 'cache\auto-ground'
}
$source = Join-Path $OutDir $Her
$ready = Join-Path (Join-Path $OutDir 'ready') $Her
if ($Discover) {
    if (-not $Only.Count -or @($Only | Where-Object { $_ -notmatch '^auto-[a-z0-9]+(-[a-z0-9]+)*-[a-f0-9]{4}$' }).Count) {
        throw 'Discovery needs the allowed auto-<map key>-<landblock> keys'
    }
    $Rebuild = $true
    New-Item -ItemType Directory -Force -Path $source | Out-Null
}
if (-not (Test-Path -LiteralPath $source -PathType Container)) { throw "no generated ground of '$Her' under $source`: run tools\auto-ground.ps1 -Her $Her first" }

function Wait-FreeMemory {
    if (-not $IsWindows -or $MinFreeGB -le 0) { return }
    $said = $false
    while (($free = (Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory / 1MB) -lt $MinFreeGB) {
        if (-not $said) { Say ("waiting for memory: {0:0.0} GB free, {1} wanted" -f $free, $MinFreeGB); $said = $true }
        Start-Sleep -Seconds 60
    }
    if ($said) { Say 'memory is free again' }
}

function Read-Proof([string] $folder, [string] $key) { return Get-Content -LiteralPath (Join-Path $folder "$key.proof.json") -Raw | ConvertFrom-Json }

function Get-Field($object, [string] $name) {
    $property = $object.PSObject.Properties[$name]
    if ($property) { return $property.Value }
    return $null
}

# The newest result of each dungeon, by its profile's time: a re-prove writes the proof again and never the profile.
function Get-Newest {
    $newest = @{}
    foreach ($cacheKey in Get-ChildItem -LiteralPath $source -Directory) {
        foreach ($folder in Get-ChildItem -LiteralPath $cacheKey.FullName -Directory -Filter 'auto-*') {
            $key = $folder.Name
            $profile = Join-Path $folder.FullName "$key.json"
            if (-not (Test-Path -LiteralPath $profile) -or -not (Test-Path -LiteralPath (Join-Path $folder.FullName "$key.proof.json"))) { continue }
            $written = (Get-Item -LiteralPath $profile).LastWriteTimeUtc
            if (-not $newest.ContainsKey($key) -or $written -gt $newest[$key].Written) { $newest[$key] = @{ Folder = $folder.FullName; Written = $written } }
        }
    }
    return $newest
}

# A walk proof's refusals are the two a re-prove writes again (AutoGroundReprove.One).
function Test-WalkRefusalsAlone($proof) {
    return @(@(Get-Field $proof 'refusals') | Where-Object { $_ -and $_ -notmatch '^TODO\(auto-ground-(body-run|way-in-walk)\)' }).Count -eq 0
}

function Get-SourceMark([string] $folder, [string] $key) {
    $hashes = foreach ($name in "$key.json", "$key.proof.json", "$key.travel.json", "$key.creatures.json") {
        $path = Join-Path $folder $name
        if (Test-Path -LiteralPath $path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash } else { '-' }
    }
    return $hashes -join ' '
}

# Fills the ready folder from the newest results; returns the gathered keys and their source folders.
function Invoke-Gather {
    $newest = Get-Newest
    $gathered = [ordered]@{}
    foreach ($key in @($newest.Keys | Sort-Object)) {
        if (Test-WalkRefusalsAlone (Read-Proof $newest[$key].Folder $key)) { $gathered[$key] = $newest[$key].Folder }
    }
    New-Item -ItemType Directory -Force -Path $ready | Out-Null
    $kept = 0; $copied = 0; $removed = 0
    foreach ($key in $gathered.Keys) {
        $to = Join-Path $ready $key
        $markFile = Join-Path $to 'source.txt'
        $mark = Get-SourceMark $gathered[$key] $key
        if ((Test-Path -LiteralPath $markFile) -and (Get-Content -LiteralPath $markFile -Raw).Trim() -eq $mark) { $kept++; continue }
        if (Test-Path -LiteralPath $to) { Remove-Item -LiteralPath $to -Recurse -Force }
        Copy-Item -LiteralPath $gathered[$key] -Destination $to -Recurse
        Set-Content -LiteralPath $markFile -Value $mark
        $copied++
    }
    # Only a folder this script made is removed: it carries the mark.
    foreach ($folder in Get-ChildItem -LiteralPath $ready -Directory) {
        if (-not $gathered.Contains($folder.Name) -and (Test-Path -LiteralPath (Join-Path $folder.FullName 'source.txt'))) {
            Remove-Item -LiteralPath $folder.FullName -Recurse -Force
            $removed++
        }
    }
    Say "$($newest.Count) dungeon(s) have a result; $($gathered.Count) gathered ($kept as they were, $copied copied), $removed removed, $($newest.Count - $gathered.Count) left out for a refusal no new walk clears"
    return $gathered
}

$gathered = Invoke-Gather
if ($GatherOnly) { return }
if ($gathered.Count -eq 0 -and -not $Discover) { throw "no ground of '$Her' to bring up to date" }
$walkCode = Get-DoraWalkCode -ClientProject (Join-Path $checkout 'src\Lifestone.Client\Lifestone.Client.csproj')

if ($Rebuild) {
    $keys = @($gathered.Keys | Where-Object { ($Only.Count -eq 0 -or $Only -contains $_) -and ([string](Get-Field (Read-Proof $gathered[$_] $_) 'walk_code') -ne $walkCode -or ($Odds -and -not (Test-Path -LiteralPath (Join-Path $gathered[$_] "$_.odds.json")))) })
    $keys += @($Only | Where-Object { $_ -and -not $gathered.Contains($_) })
    Say "rebuilding $($keys.Count) ground(s) with the kit of $Kit"
    $generation = @()
    if ($Discover -and $keys.Count) {
        # Index the world once for this sheet, then prove only allowed missing or stale destinations.
        Say "discovering $($keys.Count) allowed dungeon(s) from the world maps"
        & $pwshExe -NoProfile -File (Join-Path $PSScriptRoot 'dungeon-fit.ps1') -Her $Her -Rating -SvgTop 0
        if ($LASTEXITCODE -ne 0) { throw "the dungeon rating failed (exit $LASTEXITCODE)" }
        $generation += '-Rating'
        if ($LandGraph) { $generation += @('-LandGraph', $LandGraph) }
    }
    $done = 0
    foreach ($key in $keys) {
        $done++
        Wait-FreeMemory
        $clock = [System.Diagnostics.Stopwatch]::StartNew()
        $output = & $pwshExe -NoProfile -File (Join-Path $PSScriptRoot 'auto-ground.ps1') -Her $Her -Dungeon $key.Substring(5) -Kit $Kit @givenOut @generation 2>&1
        $exit = $LASTEXITCODE
        $why = if ($exit -ne 0) { ": $(@($output | Where-Object { "$_" -match 'Error|Exception|no dungeon map|refused' } | Select-Object -Last 1) -join '')" } else { '' }
        Say ("{0}/{1} {2}: {3} in {4:0} s{5}" -f $done, $keys.Count, $key, $(if ($exit -eq 0) { 'generated' } else { "failed (exit $exit)" }), $clock.Elapsed.TotalSeconds, $why)
    }
    $gathered = Invoke-Gather
}

if ($gathered.Count -eq 0) {
    Say "no generated dungeon passed. The game can still use other allowed grounds"
    return
}
$graphArgs = @(if ($LandGraph) { '-LandGraph', $LandGraph })
& $pwshExe -NoProfile -File (Join-Path $PSScriptRoot 'auto-ground.ps1') -Reprove $ready @graphArgs
if ($LASTEXITCODE -ne 0) { throw "the re-prove did not finish (exit $LASTEXITCODE)" }

$stand = @($gathered.Keys | Where-Object {
        $proof = Read-Proof (Join-Path $ready $_) $_
        [string](Get-Field $proof 'walk_code') -eq $walkCode -and @(@(Get-Field $proof 'refusals') | Where-Object { $_ }).Count -eq 0
    })
Say "$($stand.Count) of $($gathered.Count) ground(s) stand. The game takes them with --autopilot-grounds-dir=$ready (tools\climb.ps1 -GroundsDir ready)"

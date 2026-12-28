<#
.SYNOPSIS
    Which dungeons a character can run, and what each pays an hour: every dungeon map of the world ranked for one
    character's sheet by ACE's own combat code, cached so nothing is worked out twice (docs/dungeon-fit.md).

.DESCRIPTION
    Takes a character from the shard (-Her) and, if asked, a what-if sheet on top (-Set: attributes, skills, vitals,
    level; -Bars, -Wield, -With, -Quests), and answers "which dungeons can she run, and how well":

      1. her sheet as ACE holds it after the stand-ins (fight-sim sheet): its SHA-256, with the simulator's own
         sources, the ACE build and the death model, is the run's key;
      2. the world's dungeon maps (world walk maps), built once per world SQL, dats and maps code;
      3. her numbers against every creature kind the maps place (fight-sim kills), with her heals by default;
      4. the spot ranking (world walk spots --spots-out), and each mixed pack it asks about (fight-sim packs, split
         over -Workers processes) until it asks about none it lacks;
      5. the report: fit.md and fit.tsv in the run's folder, a line in the cache's index.tsv.

    Everything goes under <main checkout>\cache\dungeon-fit\ (gitignored: the maps are dat-derived and never
    committed). A step whose output exists for the same key is reused: a second run of the same sheet costs the spot
    ranking only (seconds). It reads the world and shard databases through the simulator (queries only), opens no
    socket, starts no backend and runs at BelowNormal beside a live run (CLAUDE.md, "Numbers come from the corpus").

      pwsh -File tools\dungeon-fit.ps1 -Her Qwinnie
      pwsh -File tools\dungeon-fit.ps1 -Her Qwinnie -Set "War Magic=420,Life Magic=400,health=300,level=80"
      pwsh -File tools\dungeon-fit.ps1 -Her Qwinnie -Quests "BlackSpearTemple_Flag"
      pwsh -File tools\dungeon-fit.ps1 -Her Qwinnie -BoltsOnly          the maps' validated bolts-only model

.PARAMETER Her
    The character on the shard whose sheet is the start (fight-sim --her).

.PARAMETER HerSheet
    A sheet file fight-sim wrote (fight-sim sheet --sheet-file, or --save-dump from a shard backup): her save in it is
    what every fight-sim step builds her from, in place of the shard (fight-sim --her-sheet, docs/fight-sim.md, "Her
    sheet as a file"). For a character whose save has moved on: a climber re-created, a sheet kept from a level.

.PARAMETER Set
    A what-if sheet: "Name=N,..." of attributes, skills (ACE's names, spaces allowed), health/stamina/mana and level,
    as ACE reads them with her enchantments in; "Name.base=N" before them (fight-sim --set, docs/fight-sim.md).

.PARAMETER Bars
    Her maximum vitals as a stand-in (fight-sim --bars).

.PARAMETER Wield
    A caster or a weapon she carries, put in her hands (fight-sim --wield).

.PARAMETER Wear
    Pieces of the world's items to wear or wield in place of what lies over the same part (fight-sim --wear).

.PARAMETER Enchant
    Spells stood on her, separated by semicolons (fight-sim --enchant).

.PARAMETER With
    Spells to treat as known, separated by semicolons (fight-sim --with).

.PARAMETER Quests
    Quests to treat as held, separated by semicolons, so the portals they gate let her in (fight-sim --quests).

.PARAMETER Build
    A build file: six starting attributes on the base character -Her (docs/dungeon-fit.md, "A build at any level").
    The build is grown to -Level (default: the base's level) by the climber's own spending rules, and fights as that
    character. The run's folder is named after the build file.

.PARAMETER BuildBuffs
    With -Build: "self" (the default) re-casts each buff line she buys at the highest level she knows and casts at the
    ladder's buff chance with the grown skills. "base" keeps the base's buffs as saved, the buff bot's included. "bot"
    stands the round the build's kind asks the buff bot for on it, and casts only its own lines the round does not hold.

.PARAMETER BoltsOnly
    Judge packs by the bolts-only race (no heal, no mana count), the model the maps were checked against live, in
    place of the fights with her heals.

.PARAMETER Rating
    Her numbers from the client's closed-form rating (docs/rating.md) in place of the simulator's fights: the kills
    and packs steps are not run, and the spot ranking rates each kind and each pack as it asks (world walk spots
    --rating-sheet). Seconds in place of more than an hour; how far the rating is from the simulator is the accuracy
    table of docs/rating.md. Which kinds ACE lets be attacked is read from the newest simulated run's kills.json in
    the cache (a world fact the bestiary does not hold yet). Not with -Route.

.PARAMETER HealedFights
    Fights with her heals at each pack size (default 200: the 1-in-100 bar resolved to two fights).

.PARAMETER Workers
    Simulator processes for the packs (default 4, the world walk's Light-mode limit).

.PARAMETER Top
    Dungeons listed in the report (default 30).

.PARAMETER SvgTop
    Pictures kept of the best open dungeons, with her spots drawn (default 25).

.PARAMETER Level
    Rank her as if she were this level: it opens or shuts the portals' level limits, and costs only the ranking (her
    fight numbers do not read it: ACE reads a killer's level only for the rare-drop rule, Creature_Death.cs:593-601).
    A "level=N" entry of -Set is taken as this.

.PARAMETER Nearest
    When no run holds her numbers for exactly this sheet, reuse her latest run worked out with the same simulator
    code and model, and say in the report how its sheet differs from now. A climber playing live changes her sheet
    as she spends experience, so an exact key rarely holds. Without -Nearest the run names that nearest run and its
    differences, then works her numbers out afresh.

.PARAMETER Route
    Check a quest's route in place of ranking the dungeons: the legs of the quest file src\Lifestone.Client\Session\Quests\quests\<Route>.json (its route), else of <cache>\routes\<Route>.json, or -RouteFile, each judged for her: the way
    there over the world's portals, the map walk inside each dungeon to its goals and exit (doors, levers, jumps, packs), and the fights the legs
    name (docs/dungeon-fit.md, "Routes"). The report is route.md in the level's folder under route-<Route>.

.PARAMETER RouteFile
    The leg list for -Route, in place of the quest file's route or <cache>\routes\<Route>.json.

.PARAMETER Lockpick
    Her Lockpick as a what-if, in place of her sheet's (untrained when the sheet has none): the doors of the ranking and of -Route open to it
    (docs/dungeon-fit.md, "Doors").

.PARAMETER PickBonus
    The pick's LockpickMod (default 0: a Plain pick, weenie 513).

.PARAMETER LockTries
    Her tries at one lock (default 20: a Plain pick's uses, weenie 513 Structure).

.PARAMETER Refresh
    Work out her numbers again even when the cache holds them for this key.

.PARAMETER RefreshMaps
    Build the world's dungeon maps again even when the cache holds them.

.PARAMETER CacheRoot
    Where the cache lives (default <main checkout>\cache\dungeon-fit).
#>
[CmdletBinding(PositionalBinding = $false)]
param(
    [Parameter(Mandatory)][string]$Her,
    [string]$HerSheet,
    [string]$Set,
    [string]$Bars,
    [string]$Wield,
    [string]$Wear,
    [string]$Enchant,
    [string]$With,
    [string]$Quests,
    [string]$Build,
    [ValidateSet('self', 'base', 'bot')][string]$BuildBuffs = 'self',
    [switch]$BoltsOnly,
    [switch]$Rating,
    [int]$HealedFights = 200,
    [int]$Workers = 4,
    [int]$Top = 30,
    [int]$SvgTop = 25,
    [int]$Level,
    [switch]$Nearest,
    [string]$Route,
    [string]$RouteFile,
    [int]$Lockpick = -1,
    [int]$PickBonus = 0,
    [int]$LockTries = 20,
    [switch]$Refresh,
    [switch]$RefreshMaps,
    [string]$CacheRoot,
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

# BelowNormal beside a live run (the children inherit it): parallel checks once starved the climber.
try { [System.Diagnostics.Process]::GetCurrentProcess().PriorityClass = 'BelowNormal' } catch { Write-Warning "could not lower this process's priority: $_" }

$checkout = Split-Path -Parent $PSScriptRoot
$common = (& git -C $checkout rev-parse --path-format=absolute --git-common-dir).Trim()
$main = Split-Path -Parent $common
if (-not $CacheRoot) { $CacheRoot = Join-Path $main 'cache\dungeon-fit' }
New-Item -ItemType Directory -Force $CacheRoot | Out-Null
$clock = [System.Diagnostics.Stopwatch]::StartNew()
$steps = [System.Collections.Generic.List[object]]::new()
function Say([string]$text) { Write-Host ("[dungeon-fit {0,6:0}s] {1}" -f $clock.Elapsed.TotalSeconds, $text) }
function Step([string]$name, [string]$how) { $steps.Add([ordered]@{ step = $name; how = $how; at_s = [math]::Round($clock.Elapsed.TotalSeconds) }); Say "$name`: $how" }

function HashText([string]$text) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try { return [Convert]::ToHexString($sha.ComputeHash([System.Text.Encoding]::UTF8.GetBytes($text))).ToLowerInvariant() } finally { $sha.Dispose() }
}

# A folder set's sources as one hash: each file's path under the checkout and its SHA-256, in order; files whose name matches $skip left out.
function HashSources([string[]]$folders, [string[]]$extensions, [string]$skip = '^$') {
    $lines = foreach ($folder in $folders) {
        Get-ChildItem (Join-Path $checkout $folder) -Recurse -File | Where-Object { $_.Extension -in $extensions -and $_.FullName -notmatch '[\\/](bin|obj)[\\/]' -and $_.Name -notmatch $skip } |
            Sort-Object FullName | ForEach-Object { '{0} {1}' -f [System.IO.Path]::GetRelativePath($checkout, $_.FullName).Replace('\', '/'), (Get-FileHash $_.FullName -Algorithm SHA256).Hash }
    }
    return HashText ($lines -join "`n")
}

# A big input's SHA-256, kept by path, size and time so it is read once.
function HashBigFile([string]$path) {
    $item = Get-Item $path
    $memo = Join-Path $CacheRoot 'file-hashes.json'
    $known = if (Test-Path $memo) { Get-Content $memo -Raw | ConvertFrom-Json -AsHashtable } else { @{} }
    $id = '{0}|{1}|{2}' -f $item.FullName, $item.Length, $item.LastWriteTimeUtc.Ticks
    if (-not $known.ContainsKey($id)) {
        $known[$id] = (Get-FileHash $path -Algorithm SHA256).Hash.ToLowerInvariant()
        $known | ConvertTo-Json | Set-Content $memo
    }
    return $known[$id]
}

# An exclusive lock on a file, held until the handle is disposed: two runs never write one folder at once.
function TakeLock([string]$path) {
    for ($try = 0; $try -lt 600; $try++) {
        try { return [System.IO.File]::Open($path, 'OpenOrCreate', 'ReadWrite', 'None') } catch [System.IO.IOException] { if ($try -eq 0) { Say "waiting for another run's lock: $path" }; Start-Sleep -Seconds 2 }
    }
    throw "the lock $path was not released in 20 minutes"
}

# --- The inputs -------------------------------------------------------------------------------------------------
$runtime = Find-LifestoneServerRuntime -RepoRoot $checkout
$worldSql = Find-LifestoneWorldArchive -RepoRoot $checkout
$datDir = if ($env:LIFESTONE_DAT_DIR) { $env:LIFESTONE_DAT_DIR } else { Join-Path (Split-Path -Parent (Split-Path -Parent $runtime)) 'client' }
$dats = @(Get-ChildItem $datDir -File -Filter '*.dat' | Sort-Object Name)
if ($dats.Count -eq 0) { throw "no retail dats in $datDir" }
$aceDll = Join-Path $runtime 'ace/ACE.Server.dll'
if (-not (Test-Path $aceDll)) { throw "no ACE build at $aceDll" }

# --- The tools ----------------------------------------------------------------------------------------------------
$fightSimPs = Join-Path $PSScriptRoot 'fight-sim.ps1'
$fightSimDll = Join-Path $checkout 'cache\fight-sim\bin\Lifestone.FightSim.dll'
$worldWalkBin = Join-Path $checkout 'cache\dungeon-fit-bin\worldwalk'
$worldWalkDll = Join-Path $worldWalkBin 'Lifestone.WorldWalk.dll'
$walkSources = @(Get-ChildItem (Join-Path $checkout 'src') -Directory | Where-Object Name -in 'Lifestone.WorldWalk', 'Lifestone.Client', 'Lifestone.Data' | ForEach-Object { Get-ChildItem $_.FullName -Recurse -File } | Where-Object { $_.Extension -in '.cs', '.csproj', '.json' -and $_.FullName -notmatch '[\\/](bin|obj)[\\/]' })
$newestWalk = ($walkSources | Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1).LastWriteTimeUtc
if (-not (Test-Path $worldWalkDll) -or (Get-Item $worldWalkDll).LastWriteTimeUtc -lt $newestWalk) {
    Step 'build' 'the world walk (src\Lifestone.WorldWalk, Release)'
    $log = Join-Path $checkout 'cache\dungeon-fit-bin\worldwalk.build.log'
    New-Item -ItemType Directory -Force (Split-Path -Parent $log) | Out-Null
    & $dotnet build (Join-Path $checkout 'src\Lifestone.WorldWalk\Lifestone.WorldWalk.csproj') -c Release --disable-build-servers -o $worldWalkBin *> $log
    if ($LASTEXITCODE -ne 0) { Get-Content $log -Tail 20 | Write-Host; throw "the world walk did not build (the log: $log)" }
}

# The simulator's own sources and the client folders it imports (its using lines: Session.Casting, Grounds, Mage, Scenarios, Vitals), the ACE build and the world SQL its database came from: what its numbers are a function of,
# beside her sheet. A change outside these that alters a number is not seen: -Refresh then (docs/dungeon-fit.md). The rating's check (RateCheck*.cs) reads the simulator's numbers and makes none, so it is left out,
# and so are the spot ranking's own files (Grounds\Maps\Spot*.cs), which only the rating's check of the simulator imports.
$fightKey = HashText ((@(
    (HashSources @('tools\fight-sim') @('.cs', '.csproj') '^RateCheck'),
    (HashSources @('src\Lifestone.Client\Session\Casting', 'src\Lifestone.Client\Session\Grounds', 'src\Lifestone.Client\Session\Mage', 'src\Lifestone.Client\Session\Scenarios', 'src\Lifestone.Client\Session\Vitals') @('.cs', '.json') '^Spot'),
    (Get-FileHash $aceDll -Algorithm SHA256).Hash,
    (HashBigFile $worldSql)
)) -join '|')

# --- 1. Her sheet ----------------------------------------------------------------------------------------------------
# A level in -Set is the ranking's, not the fight's: taken out, so a level-only what-if reuses her numbers.
if ($Set) {
    $entries = @($Set -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    foreach ($entry in $entries | Where-Object { $_ -match '^level\s*=\s*(\d+)$' }) { if (-not $Level) { $Level = [int]$Matches[1] } }
    $Set = (@($entries | Where-Object { $_ -notmatch '^level\s*=' }) -join ',')
}
$stand = [System.Collections.Generic.List[string]]::new()
if ($HerSheet) { $HerSheet = (Resolve-Path $HerSheet).Path }
foreach ($pair in @(@('--her-sheet', $HerSheet), @('--set', $Set), @('--bars', $Bars), @('--wield', $Wield), @('--wear', $Wear), @('--enchant', $Enchant), @('--with', $With), @('--quests', $Quests))) {
    if ($pair[1]) { $stand.Add($pair[0]); $stand.Add($pair[1]) }
}
if ($Build) {
    # A build grown to the level on the base: the level is the build's (its ranks follow it), so it is passed to the simulator too.
    $Build = (Resolve-Path $Build).Path
    $stand.Add('--build'); $stand.Add($Build); $stand.Add('--build-buffs'); $stand.Add($BuildBuffs)
    if ($Level) { $stand.Add('--build-level'); $stand.Add("$Level") }
}
$scratch = Join-Path $CacheRoot 'tmp'
New-Item -ItemType Directory -Force $scratch | Out-Null
$sheetTmp = Join-Path $scratch ("sheet-{0}.json" -f [guid]::NewGuid().ToString('n'))
Step 'sheet' "fight-sim sheet --her $Her $($stand -join ' ')"
$out = & pwsh -NoProfile -File $fightSimPs sheet --her $Her @stand --sheet-file $sheetTmp 2>&1
if ($LASTEXITCODE -ne 0) { $out | Write-Host; throw 'fight-sim sheet failed' }
$out | Where-Object { "$_" -match 'stand-in|TODO|^build:|^her save:' } | ForEach-Object { Say "  $_" }
$sheetText = Get-Content $sheetTmp -Raw
$sheet = $sheetText | ConvertFrom-Json
if ($Rating -and ($Route -or $BoltsOnly)) { throw '-Rating ranks the dungeons by the rating: give no -Route or -BoltsOnly with it' }
$model = if ($Rating) { 'rating' } elseif ($BoltsOnly) { 'bolts-only' } else { "healed-$HealedFights" }

# The display list only has names and WCIDs. Two sceptres of the same kind
# can have different modifiers. Keep the instance IDs in the exact cache key.
function Get-EquippedIds($s) {
    if ($s.PSObject.Properties['save'] -and $s.save -and $s.save.PSObject.Properties['wielded']) {
        return (@($s.save.wielded | Sort-Object) -join ',')
    }
    return ''
}

# The live opener checks the count of each component. Ignore inventory order,
# stack splits and object IDs when the held quantities are identical.
function Get-FightStock($s) {
    if (-not $s.PSObject.Properties['save'] -or -not $s.save -or -not $s.save.PSObject.Properties['tables']) { return '' }
    $tables = $s.save.tables
    if (-not $tables -or -not $tables.PSObject.Properties['biota']) { return '' }
    $stacks = @{}
    if ($tables.PSObject.Properties['biota_properties_int']) {
        foreach ($row in $tables.biota_properties_int) {
            if ($row.type -eq 12) { $stacks[[long]$row.object_Id] = $row.value } # AppraisalIds.StackSize
        }
    }
    $stock = @{}
    foreach ($item in $tables.biota) {
        if ($item.id -eq $s.save.character_id) { continue }
        $id = [long]$item.id
        $count = if ($stacks.ContainsKey($id)) { $stacks[$id] } else { 1 }
        $stock[[long]$item.weenie_Class_Id] += $count
    }
    return (($stock.Keys | Sort-Object | ForEach-Object { "$_=$($stock[$_])" }) -join ',')
}

# The saved level determines the XP between vital refills. Portal quests
# and any override of the portal level are applied at ranking time.
function FightSheet($s) {
    $copy = $s | Select-Object * -ExcludeProperty portal_quests, save
    $copy | Add-Member -NotePropertyName equipped_ids -NotePropertyValue (Get-EquippedIds $s)
    $copy | Add-Member -NotePropertyName held_counts -NotePropertyValue (Get-FightStock $s)
    $copy.stand_ins = $s.stand_ins | Select-Object * -ExcludeProperty quests
    return $copy | ConvertTo-Json -Depth 10 -Compress
}

# What differs between two sheets, in her figures: attributes and skills as ACE reads them, vitals' maxima, the book, the hands, the enchantments.
function SheetDiff($was, $now) {
    $d = [System.Collections.Generic.List[string]]::new()
    foreach ($part in @(@('attributes', 'current'), @('vitals', 'max'), @('skills', 'current'))) {
        $a = @{}; foreach ($x in @($was.($part[0]))) { $a[$x.name] = $x.($part[1]) }
        $b = @{}; foreach ($x in @($now.($part[0]))) { $b[$x.name] = $x.($part[1]) }
        foreach ($k in @($a.Keys + $b.Keys | Sort-Object -Unique)) { if ("$($a[$k])" -ne "$($b[$k])") { $d.Add("$k $(if ($a.ContainsKey($k)) { $a[$k] } else { '-' }) -> $(if ($b.ContainsKey($k)) { $b[$k] } else { '-' })") } }
    }
    if (@($was.spells).Count -ne @($now.spells).Count) { $d.Add("spells known $(@($was.spells).Count) -> $(@($now.spells).Count)") }
    $wa = (@($was.wielded | ForEach-Object { $_.name }) -join ', '); $wb = (@($now.wielded | ForEach-Object { $_.name }) -join ', ')
    if ($wa -ne $wb -or (Get-EquippedIds $was) -ne (Get-EquippedIds $now)) { $d.Add("wielded changed") }
    if ((Get-FightStock $was) -ne (Get-FightStock $now)) { $d.Add("inventory counts changed") }
    if ($was.level -ne $now.level) { $d.Add("level $($was.level) -> $($now.level)") }
    if ((@($was.enchantments) | ConvertTo-Json -Compress -Depth 4) -ne (@($now.enchantments) | ConvertTo-Json -Compress -Depth 4)) { $d.Add("enchantments $(@($was.enchantments).Count) -> $(@($now.enchantments).Count) (or their values)") }
    return , $d
}

# Include changes to the combat model in the cache key for both the live rating and the simulator.
$runKey = if ($Rating) {
    # Closed-form results depend on the rating code as well as the spell and combat tables.
    $ratingKey = HashSources @('src/Lifestone.Client/Session/Rating') @('.cs')
    HashText ("$(FightSheet $sheet)|rating|$ratingKey|$fightKey")
} else { HashText ("$(FightSheet $sheet)|$fightKey|$model") }
$who = if ($Build) { "build-$([IO.Path]::GetFileNameWithoutExtension($Build))-$BuildBuffs" } else { $sheet.character }
$whoName = if ($Build) { "the build '$($sheet.stand_ins.build.name)' ($($sheet.stand_ins.build.start); on $($sheet.character), her own buffs: $BuildBuffs)" } else { $sheet.character }
$safeName = ($who -replace '[^A-Za-z0-9_-]', '_')
$runDir = Join-Path $CacheRoot ("runs\{0}\{1}" -f $safeName, $runKey.Substring(0, 12))
$reused = $null
if (-not $Rating -and -not (Test-Path (Join-Path $runDir 'kills.json')) -and -not $Refresh) {
    # No run for exactly this sheet: the latest of hers worked out with the same simulator code and model, and how its sheet differs from now.
    $near = @(Get-ChildItem (Join-Path $CacheRoot "runs\$safeName") -Directory -ErrorAction SilentlyContinue | Where-Object { (Test-Path (Join-Path $_.FullName 'run.json')) -and (Test-Path (Join-Path $_.FullName 'kills.json')) } |
        ForEach-Object { [pscustomobject]@{ Dir = $_.FullName; Run = (Get-Content (Join-Path $_.FullName 'run.json') -Raw | ConvertFrom-Json) } } |
        Where-Object { $_.Run.fight_code -eq $fightKey -and $_.Run.model -eq $model } | Sort-Object { $_.Run.kills_utc } -Descending)
    if ($near.Count) {
        $diff = SheetDiff (Get-Content (Join-Path $near[0].Dir 'sheet.json') -Raw | ConvertFrom-Json) $sheet
        $what = if ($diff.Count) { $diff -join '; ' } else { 'nothing in her figures' }
        $near[0].Run.kills_utc = ([datetime]$near[0].Run.kills_utc).ToUniversalTime().ToString('yyyy-MM-dd HH:mm') + ' UTC'
        if ($Nearest) {
            $reused = "her numbers of $($near[0].Run.kills_utc) (folder $($near[0].Dir)), whose sheet differs from now by: $what"
            $runDir = $near[0].Dir
            Say "reusing (-Nearest) $reused"
        }
        else {
            Say "no run for this exact sheet; the nearest, of $($near[0].Run.kills_utc), differs by: $what. -Nearest reuses it; working her numbers out afresh"
        }
    }
}
$rankLevel = if ($Level) { $Level } else { [int]$sheet.level }
if ($rankLevel -ne [int]$sheet.level) {
    # The folder is named by the level ranked at (its portal gates); her fights are her sheet's. A reader of level-N must not take it for her at N.
    Write-Warning "level-$rankLevel ranks her level-$($sheet.level) sheet: her skills, vitals and book are level $($sheet.level)'s, only the portals' level gates are $rankLevel's (manifest.json sheet_level)"
}
$viewDir = Join-Path $runDir "level-$rankLevel" # one ranking a level: her kills and packs are the run's, whatever the level
New-Item -ItemType Directory -Force $viewDir | Out-Null
$runLock = TakeLock (Join-Path $runDir 'run.lock')
try {
    Move-Item $sheetTmp (Join-Path $viewDir 'sheet.json') -Force # the sheet this ranking was asked for
    if (-not (Test-Path (Join-Path $runDir 'sheet.json'))) { Copy-Item (Join-Path $viewDir 'sheet.json') (Join-Path $runDir 'sheet.json') } # the sheet her numbers are for
    Say "her run's folder: $runDir"

    # --- 2. The world's dungeon maps -----------------------------------------------------------------------------
    $mapsKey = HashText ((@(
        (HashBigFile $worldSql),
        ($dats | ForEach-Object { '{0}:{1}:{2}' -f $_.Name, $_.Length, $_.LastWriteTimeUtc.Ticks }) -join ',',
        (HashSources @('src\Lifestone.WorldWalk', 'src\Lifestone.Client\Session\Grounds\Maps', 'src\Lifestone.Client\Session\Grounds\GroundDraft.cs', 'src\Lifestone.Client\Session\Grounds\WorldSqlDump.cs') @('.cs') '^(Spot|WorldWalkOptions)') # the spots verb's own files are not the maps' code; the draft places the maps' generators and slots
    )) -join '|')
    $mapsDir = Join-Path $CacheRoot ("maps\{0}" -f $mapsKey.Substring(0, 12))
    $mapsDone = "$mapsDir.complete.json" # beside the folder: the spots verb reads every .json inside it as a map
    New-Item -ItemType Directory -Force (Split-Path -Parent $mapsDir) | Out-Null
    $mapsLock = TakeLock "$mapsDir.lock"
    try {
        if ($RefreshMaps -and (Test-Path $mapsDir)) { Remove-Item $mapsDir -Recurse -Force }
        if (Test-Path $mapsDone) {
            Step 'maps' "cached: $mapsDir"
        }
        else {
            Step 'maps' "building the world map cache at $mapsDir (room and jump checks first, then one file per dungeon). Progress in $mapsDir.log"
            & $dotnet $worldWalkDll maps "--out=$mapsDir" "--world-sql=$worldSql" "--dat-dir=$datDir" '--ignore-climb=on' *> (Join-Path $CacheRoot ("maps\{0}.log" -f $mapsKey.Substring(0, 12)))
            if ($LASTEXITCODE -ne 0 -or -not (Test-Path (Join-Path $mapsDir 'wcids.txt'))) { throw "the world walk's maps verb failed (exit $LASTEXITCODE; its log beside $mapsDir)" }
            [ordered]@{ world_sql = $worldSql; world_sql_sha256 = (HashBigFile $worldSql); dats = @($dats | ForEach-Object { $_.Name }); maps_code = $mapsKey; built_utc = (Get-Date).ToUniversalTime().ToString('o') } | ConvertTo-Json | Set-Content $mapsDone
        }
    }
    finally { $mapsLock.Dispose() }
    $wcids = @(Get-Content (Join-Path $mapsDir 'wcids.txt') | Where-Object { $_.Trim() })

    # --- 3. Her numbers against every kind the maps place --------------------------------------------------------
    $healed = if ($BoltsOnly) { @() } else { @('--healed', '--healed-fights', "$HealedFights") }
    $killsFile = Join-Path $runDir 'kills.json'
    $haveKills = $false
    if ($Rating) {
        Step 'kills' "the rating in place of fight-sim kills and packs: her numbers are rated inside the spot ranking (which kinds ACE lets be attacked is the bestiary's own column)"
        Copy-Item (Join-Path $viewDir 'sheet.json') (Join-Path $runDir 'sheet.json') -Force
        [ordered]@{ character = $sheet.character; sheet_level = $sheet.level; fight_code = 'the rating'; model = $model; stand_ins = ($stand -join ' '); kills_utc = (Get-Date).ToUniversalTime().ToString('o') } | ConvertTo-Json | Set-Content (Join-Path $runDir 'run.json')
    }
    elseif ((Test-Path $killsFile) -and -not $Refresh) {
        $held = [System.Collections.Generic.HashSet[string]]::new([string[]]@((Get-Content $killsFile -Raw | ConvertFrom-Json).creatures | ForEach-Object { "$($_.wcid)" }), [StringComparer]::Ordinal)
        $missing = @($wcids | Where-Object { -not $held.Contains($_.Trim()) })
        $haveKills = $missing.Count -eq 0
        if (-not $haveKills) { Say "the cached kills lack $($missing.Count) kinds the maps place: worked out again" }
    }
    if ($Rating) { }
    elseif ($haveKills) {
        Step 'kills' "cached: $killsFile"
    }
    else {
        # The kinds split over the workers, each a simulator process of its own (as the packs below), their files merged into one: every kind's row, every restore, the first part's header.
        $n = [math]::Max(1, [math]::Min($Workers, $wcids.Count))
        Step 'kills' "fight-sim kills against $($wcids.Count) creature kinds over $n processes ($model)"
        $quote = { param($text) '"' + ($text -replace '"', '\"') + '"' }
        $parts = @(for ($w = 0; $w -lt $n; $w++) { , [System.Collections.Generic.List[string]]::new() })
        for ($k = 0; $k -lt $wcids.Count; $k++) { $parts[$k % $n].Add($wcids[$k]) }
        $procs = @(for ($w = 0; $w -lt $n; $w++) {
            $chunk = Join-Path $runDir ("kills-part{0}.txt" -f $w)
            $parts[$w] | Set-Content $chunk
            $argv = @((& $quote $fightSimDll), 'kills', '--her', (& $quote $Her)) + @($stand | ForEach-Object { & $quote $_ }) + $healed + @('--wcid-list', (& $quote $chunk), '--kills-file', (& $quote (Join-Path $runDir ("kills-part{0}.json" -f $w))))
            Start-Process -FilePath $dotnet -ArgumentList $argv -WorkingDirectory $checkout -NoNewWindow -PassThru `
                -RedirectStandardOutput (Join-Path $runDir ("kills-part{0}.out" -f $w)) -RedirectStandardError (Join-Path $runDir ("kills-part{0}.err" -f $w))
        })
        $procs | ForEach-Object { $_.WaitForExit() }
        $out = @(for ($w = 0; $w -lt $n; $w++) { Get-Content (Join-Path $runDir ("kills-part{0}.out" -f $w)); Get-Content (Join-Path $runDir ("kills-part{0}.err" -f $w)) })
        $out | Set-Content (Join-Path $runDir 'kills.log')
        for ($w = 0; $w -lt $n; $w++) {
            if ($procs[$w].ExitCode -ne 0) { Get-Content (Join-Path $runDir ("kills-part{0}.err" -f $w)) -Tail 20 | Write-Host; throw "fight-sim kills worker $w failed (exit $($procs[$w].ExitCode))" }
        }
        $merged = $null
        $rows = [System.Collections.Generic.List[object]]::new()
        $restored = [System.Collections.Generic.List[object]]::new()
        for ($w = 0; $w -lt $n; $w++) {
            $part = Get-Content (Join-Path $runDir ("kills-part{0}.json" -f $w)) -Raw | ConvertFrom-Json
            foreach ($row in @($part.creatures)) { $rows.Add($row) }
            foreach ($r in @($part.her_restored)) { if ($r) { $restored.Add($r) } }
            if (-not $merged) { $merged = $part }
        }
        $merged.creatures = @($rows | Sort-Object { [uint32]$_.wcid })
        $merged.her_restored = @($restored)
        $merged | ConvertTo-Json -Depth 8 | Set-Content $killsFile
        Get-ChildItem $runDir -Filter 'kills-part*' | Remove-Item -Force
        $out | Where-Object { "$_" -match '^kills:|TODO\(fight-sim-her-drift\)' } | Select-Object -Unique | ForEach-Object { Say "  $_" }
        Copy-Item (Join-Path $viewDir 'sheet.json') (Join-Path $runDir 'sheet.json') -Force
        [ordered]@{ character = $sheet.character; sheet_level = $sheet.level; fight_code = $fightKey; model = $model; stand_ins = ($stand -join ' '); kills_utc = (Get-Date).ToUniversalTime().ToString('o') } | ConvertTo-Json | Set-Content (Join-Path $runDir 'run.json')
    }

    $packsFile = Join-Path $runDir 'packs.json'
    # Her Lockpick for the doors of the ranking and the route: -Lockpick, else her sheet's when trained (ACE refuses an untrained pick, Lock.cs UseUnlocker).
    $pickSkill = if ($Lockpick -ge 0) { "$Lockpick" } else {
        $lp = @($sheet.skills) | Where-Object { $_.name -eq 'Lockpick' -and $_.advancement -in 'Trained', 'Specialized' } | Select-Object -First 1
        if ($lp) { "$($lp.current)" } else { 'untrained' }
    }
    if ($Route) {
        # --- 4r. A quest's route in place of the ranking (docs/dungeon-fit.md, "Routes") --------------------------------
        $quote = { param($text) '"' + ($text -replace '"', '\"') + '"' }
        # One simulator process for a short list (a route asks about few kinds and packs): its file written to $part.
        function RunSim([string]$verb, [string[]]$list, [string]$listFlag, [string]$fileFlag, [string]$part) {
            $chunk = "$part.txt"
            $list | Set-Content $chunk
            $argv = @((& $quote $fightSimDll), $verb, '--her', (& $quote $Her)) + @($stand | ForEach-Object { & $quote $_ }) + $healed + @($listFlag, (& $quote $chunk), $fileFlag, (& $quote $part))
            $proc = Start-Process -FilePath $dotnet -ArgumentList $argv -WorkingDirectory $checkout -NoNewWindow -PassThru -RedirectStandardOutput "$part.out" -RedirectStandardError "$part.err"
            $proc.WaitForExit()
            if ($proc.ExitCode -ne 0) { Get-Content "$part.err" -Tail 20 | Write-Host; throw "fight-sim $verb for the route failed (exit $($proc.ExitCode))" }
            $read = Get-Content $part -Raw | ConvertFrom-Json
            Remove-Item $chunk, $part, "$part.out", "$part.err" -Force
            return $read
        }

        if (-not $RouteFile) {
            # The quest file holds its own leg list (its route), so the route checked is the steps' route; a cache leg list stands for a quest with no file yet.
            $questFile = Join-Path $checkout "src\Lifestone.Client\Session\Quests\quests\$Route.json"
            $RouteFile = if ((Test-Path $questFile) -and (Get-Content $questFile -Raw | ConvertFrom-Json).PSObject.Properties['route']) { $questFile } else { Join-Path $CacheRoot "routes\$Route.json" }
        }
        if (-not (Test-Path $RouteFile)) { throw "no leg list for the route '$Route' at $RouteFile" }
        $legs = Get-Content $RouteFile -Raw | ConvertFrom-Json
        if ($legs.PSObject.Properties['route']) { $legs = $legs.route }

        # The kinds the legs fight that the maps place none of: her numbers for them, kept beside the run's kills.
        $routeKinds = @($legs.legs | ForEach-Object { if ($_.PSObject.Properties['fights']) { $_.fights } } | ForEach-Object { $_.pack -split ',' } | ForEach-Object { ($_ -split 'x')[0].Trim() } | Sort-Object -Unique)
        $routeKillsFile = Join-Path $runDir 'kills-route.json'
        $have = [System.Collections.Generic.HashSet[string]]::new([string[]]@((Get-Content $killsFile -Raw | ConvertFrom-Json).creatures | ForEach-Object { "$($_.wcid)" }), [StringComparer]::Ordinal)
        if (Test-Path $routeKillsFile) { foreach ($c in (Get-Content $routeKillsFile -Raw | ConvertFrom-Json).creatures) { [void]$have.Add("$($c.wcid)") } }
        $lack = @($routeKinds | Where-Object { -not $have.Contains($_) })
        if ($lack.Count) {
            Step 'kills' "fight-sim kills against the route's $($lack.Count) kinds the maps place none of ($($lack -join ', '))"
            $new = RunSim 'kills' $lack '--wcid-list' '--kills-file' (Join-Path $runDir 'kills-route-part.json')
            if (Test-Path $routeKillsFile) { $new.creatures = @((Get-Content $routeKillsFile -Raw | ConvertFrom-Json).creatures) + @($new.creatures) }
            $new | ConvertTo-Json -Depth 8 | Set-Content $routeKillsFile
        }

        # Her kills for the verb: the run's, with the route's kinds added.
        $merged = Get-Content $killsFile -Raw | ConvertFrom-Json
        if (Test-Path $routeKillsFile) { $merged.creatures = @($merged.creatures) + @((Get-Content $routeKillsFile -Raw | ConvertFrom-Json).creatures) }
        $routeDir = Join-Path $viewDir ("route-$Route" + $(if ($Lockpick -ge 0) { "-lockpick$Lockpick" } else { '' }))
        New-Item -ItemType Directory -Force $routeDir | Out-Null
        $mergedFile = Join-Path $routeDir 'kills.json'
        $merged | ConvertTo-Json -Depth 8 | Set-Content $mergedFile
        $travelFile = Join-Path $checkout 'src\Lifestone.Client\Session\Travel\travel-routes.json'
        for ($round = 1; $round -le 3; $round++) {
            $routeArgs = @('spots', "--out=$mapsDir", "--kills=$mergedFile", "--route=$RouteFile", "--route-out=$routeDir", "--world-sql=$worldSql", "--level=$rankLevel", "--quests=$(@($sheet.portal_quests) -join ';')",
                "--lockpick=$pickSkill", "--pick-bonus=$PickBonus", "--lock-tries=$LockTries", "--travel-file=$travelFile", "--dat-dir=$datDir", "--sheet=$(Join-Path $viewDir 'sheet.json')")
            if (Test-Path $packsFile) { $routeArgs += "--packs=$packsFile" }
            Step 'route' "round $round`: world walk spots --route ($Route, level $rankLevel, Lockpick $pickSkill)"
            $out = & $dotnet $worldWalkDll @routeArgs 2>&1
            $out | Set-Content (Join-Path $routeDir ("route-round{0}.log" -f $round))
            if ($LASTEXITCODE -ne 0) { $out | Select-Object -Last 20 | Write-Host; throw "the world walk's route check failed (exit $LASTEXITCODE)" }
            $known = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
            if (Test-Path $packsFile) { foreach ($row in (Get-Content $packsFile -Raw | ConvertFrom-Json).packs) { [void]$known.Add($row.pack) } }
            $todo = @(Get-Content (Join-Path $routeDir 'packs.txt') | Where-Object { $_.Trim() -and -not $known.Contains($_) })
            if (-not $todo.Count -or $round -eq 3) { $out | Where-Object { "$_" -match '^route:' } | ForEach-Object { Say "  $_" }; break }

            # The mixed packs the route asks about, fought and merged into the run's packs file (the ranking reads the same file).
            Step 'packs' "fight-sim packs: $($todo.Count) new packs the route asks about ($model)"
            $new = RunSim 'packs' $todo '--pack-list' '--packs-file' (Join-Path $runDir 'packs-route-part.json')
            $header = if (Test-Path $packsFile) { Get-Content $packsFile -Raw | ConvertFrom-Json } else { $new }
            $rows = @(if (Test-Path $packsFile) { $header.packs }) + @($new.packs)
            $restored = @(@($header.her_restored) + @(if ($header -ne $new) { $new.her_restored }) | Where-Object { $_ })
            [ordered]@{ character = $header.character; level = $header.level; source = $header.source; death_model = $header.death_model; her_restored = $restored; packs = $rows } | ConvertTo-Json -Depth 6 | Set-Content $packsFile
        }

        Say "report: $(Join-Path $routeDir 'route.md')"
        return
    }

    # --- 4. The spot ranking, and the packs it asks about ---------------------------------------------------------
    # The doors (docs/dungeon-fit.md, "Doors"): the world SQL's locks, her Lockpick from her sheet (or -Lockpick) and her keys from her save.
    $doorArgs = @("--world-sql=$worldSql", "--lockpick=$pickSkill", "--pick-bonus=$PickBonus", "--lock-tries=$LockTries", "--sheet=$(Join-Path $viewDir 'sheet.json')")
    $spotsDir = Join-Path $viewDir 'spots'
    $maxRounds = 10
    if ($Refresh -and (Test-Path $packsFile)) { Remove-Item $packsFile -Force }
    for ($round = 1; $round -le $maxRounds; $round++) {
        $spotArgs = @('spots', "--out=$mapsDir", "--kills=$killsFile", "--spots-out=$spotsDir", "--svg-top=$SvgTop", "--level=$rankLevel", "--quests=$(@($sheet.portal_quests) -join ';')") + $doorArgs
        if ($Rating) {
            $spotArgs = @('spots', "--out=$mapsDir", "--rating-sheet=$(Join-Path $runDir 'sheet.json')", "--dat-dir=$datDir", "--rated-kills-out=$killsFile", "--spots-out=$spotsDir", "--svg-top=$SvgTop", "--level=$rankLevel", "--quests=$(@($sheet.portal_quests) -join ';')") + $doorArgs
        }
        else {
            if (-not $BoltsOnly) { $spotArgs += @("--session-sheet=$(Join-Path $runDir 'sheet.json')", "--dat-dir=$datDir") }
            if (Test-Path $packsFile) { $spotArgs += "--packs=$packsFile" }
        }
        Step 'spots' "round $round`: world walk spots$(if ($Rating) { ' fed by the rating' } elseif (Test-Path $packsFile) { ' with the packs fought so far' })"
        $out = & $dotnet $worldWalkDll @spotArgs 2>&1
        $out | Set-Content (Join-Path $runDir ("spots-round{0}.log" -f $round))
        if ($LASTEXITCODE -ne 0) { $out | Select-Object -Last 20 | Write-Host; throw "the world walk's spots verb failed (exit $LASTEXITCODE)" }
        $out | Where-Object { "$_" -match '^spots:' } | ForEach-Object { Say "  $_" }
        $lastSpots = @($out | Where-Object { "$_" -match '^spots: (shots judged|TODO\(maps)' } | ForEach-Object { "$_" -replace '^spots: ', '' }) # the pack rule's mixes, for the report
        $lastPace = @($out | Where-Object { "$_" -match '^spots: (between kills|TODO\(dungeon-fit-pace)' } | ForEach-Object { "$_" -replace '^spots: ', '' })
        $lastDoors = @($out | Where-Object { "$_" -match '^spots: (doors:|TODO\(dungeon-fit-doors)' } | ForEach-Object { "$_" -replace '^spots: ', '' })

        $asked = @(Get-Content (Join-Path $spotsDir 'packs.txt') | Where-Object { $_.Trim() })
        if ($Rating) {
            # The rating answers every pack as the ranking asks; what is left names a kind the rating has no numbers for, and stays judged by the share rule.
            Say "  the rating judged the packs as the ranking asked; $($asked.Count) packs it could not rate are judged by the share rule"
            break
        }
        $known = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        $rows = [System.Collections.Generic.List[object]]::new()
        $header = $null
        if (Test-Path $packsFile) {
            $header = Get-Content $packsFile -Raw | ConvertFrom-Json
            foreach ($row in $header.packs) { [void]$known.Add($row.pack); $rows.Add($row) }
        }
        $todo = @($asked | Where-Object { -not $known.Contains($_) })
        if ($todo.Count -eq 0) { Say "  every pack the ranking asks about is fought"; break }
        if ($round -eq $maxRounds) { Say "  TODO(dungeon-fit-pack-rounds): after $maxRounds rounds the ranking still asks about $($todo.Count) packs it has no verdict for; they are judged by its share rule"; break }

        # The packs split over the workers, each a simulator process of its own; their rows merged into one file.
        $n = [math]::Max(1, [math]::Min($Workers, [math]::Ceiling($todo.Count / 50)))
        Step 'packs' "fight-sim packs: $($todo.Count) new packs over $n processes ($model)"
        $parts = @(for ($w = 0; $w -lt $n; $w++) { , [System.Collections.Generic.List[string]]::new() })
        for ($k = 0; $k -lt $todo.Count; $k++) { $parts[$k % $n].Add($todo[$k]) }
        $quote = { param($text) '"' + ($text -replace '"', '\"') + '"' }
        $procs = @(for ($w = 0; $w -lt $n; $w++) {
            $chunk = Join-Path $runDir ("packs-part{0}.txt" -f $w)
            $parts[$w] | Set-Content $chunk
            $argv = @((& $quote $fightSimDll), 'packs', '--her', (& $quote $Her)) + @($stand | ForEach-Object { & $quote $_ }) + $healed + @('--pack-list', (& $quote $chunk), '--packs-file', (& $quote (Join-Path $runDir ("packs-part{0}.json" -f $w))))
            Start-Process -FilePath $dotnet -ArgumentList $argv -WorkingDirectory $checkout -NoNewWindow -PassThru `
                -RedirectStandardOutput (Join-Path $runDir ("packs-part{0}.out" -f $w)) -RedirectStandardError (Join-Path $runDir ("packs-part{0}.err" -f $w))
        })
        $procs | ForEach-Object { $_.WaitForExit() }
        $restored = [System.Collections.Generic.List[string]]::new()
        if ($header) { foreach ($r in @($header.her_restored)) { if ($r) { $restored.Add($r) } } }
        for ($w = 0; $w -lt $n; $w++) {
            if ($procs[$w].ExitCode -ne 0) { Get-Content (Join-Path $runDir ("packs-part{0}.err" -f $w)) -Tail 20 | Write-Host; throw "fight-sim packs worker $w failed (exit $($procs[$w].ExitCode))" }
            $part = Get-Content (Join-Path $runDir ("packs-part{0}.json" -f $w)) -Raw | ConvertFrom-Json
            foreach ($row in $part.packs) { $rows.Add($row) }
            foreach ($r in @($part.her_restored)) { if ($r) { $restored.Add($r) } }
            if (-not $header) { $header = $part }
        }
        [ordered]@{ character = $header.character; level = $header.level; source = $header.source; death_model = $header.death_model; her_restored = $restored; packs = $rows } | ConvertTo-Json -Depth 6 | Set-Content $packsFile
        Get-ChildItem $runDir -Filter 'packs-part*' | Remove-Item -Force
        Say "  $($rows.Count) packs with a verdict; her restored afresh $($restored.Count) times"
    }

    # --- 5. The report ------------------------------------------------------------------------------------------------
    $spots = Get-Content (Join-Path $spotsDir 'spots.json') -Raw | ConvertFrom-Json
    $kills = Get-Content $killsFile -Raw | ConvertFrom-Json
    function Fact([string]$reason, [string]$pattern) {
        if ($reason -and $reason -match $pattern) { return $Matches[1] }
        return ''
    }
    # The spot ranking's reason line, in its own words ("hits 14 slots (14 Armored Tusker); 7 notice her here; the largest pack she meets is 4, ...; her time 48% busy; 108 m from the arrival").
    $reFights = '^hits \d+ slots \(([^)]*)\)'
    $reNotice = '(\d+) notice her'
    $rePack = 'largest pack she meets is (\d+)'
    $reBusy = 'her time (\d+%) busy'
    $reWalk = '([\d,.]+) m from the arrival'
    # Her bolts on the kinds at a dungeon's best spot: the chance a bolt is not resisted by each kind's Magic Defense (kills.json land and magic_defense, ACE's MagicDefenseCheck on her War Magic), lowest to highest. The
    # resisted bolts are already in the XP an hour; this shows how much of it they cost. Numbers worked out before the field: "not known" (-Refresh).
    $byWcid = @{}
    foreach ($c in @($kills.creatures)) { if ($c.PSObject.Properties['land'] -and $null -ne $c.land -and $c.PSObject.Properties['magic_defense']) { $byWcid["$($c.wcid)"] = $c } } # rows not fought (not attackable, errors) have neither
    $numbersSheet = Get-Content (Join-Path $runDir 'sheet.json') -Raw | ConvertFrom-Json
    $herWar = (@($numbersSheet.skills) | Where-Object name -eq 'WarMagic' | Select-Object -First 1).current
    function Lands($d) {
        $known = @(@($d.kinds) | ForEach-Object { $byWcid["$($_.wcid)"] } | Where-Object { $_ })
        if (-not $known.Count) { return [pscustomobject]@{ Cell = 'not known'; LandMin = ''; LandMax = ''; DefenceMin = ''; DefenceMax = '' } }
        $land = $known | Measure-Object -Property land -Minimum -Maximum
        $defence = $known | Measure-Object -Property magic_defense -Minimum -Maximum
        $pct = { param($x) '{0:0}%' -f (100 * $x) }
        $landText = if ((& $pct $land.Minimum) -eq (& $pct $land.Maximum)) { & $pct $land.Minimum } else { "$(& $pct $land.Minimum)-$(& $pct $land.Maximum)" }
        $defenceText = if ($defence.Minimum -eq $defence.Maximum) { "$($defence.Minimum)" } else { "$($defence.Minimum)-$($defence.Maximum)" }
        return [pscustomobject]@{ Cell = "$landText (MD $defenceText)"; LandMin = '{0:0.000}' -f $land.Minimum; LandMax = '{0:0.000}' -f $land.Maximum; DefenceMin = $defence.Minimum; DefenceMax = $defence.Maximum }
    }
    # A dungeon pays what the bot makes of it: its best spot held, or its round walked (the tour), whichever is more.
    function Pays($d) { [math]::Max([double]$d.xp_per_hour, [double]$d.tour_xp_per_hour) }
    $all = @($spots.dungeons | Where-Object { (Pays $_) -gt 0 })
    $open = @($all | Where-Object open_to_her | Sort-Object { Pays $_ } -Descending)
    $shut = @($all | Where-Object { -not $_.open_to_her } | Sort-Object { Pays $_ } -Descending)
    $tsv = [System.Collections.Generic.List[string]]::new()
    $tsv.Add("rank`topen`tdungeon`tkey`tlandblock`txp_per_hour`tfights`tbolts_land_min`tbolts_land_max`tmagic_defense_min`tmagic_defense_max`tnotice_her`tlargest_pack`tbusy`twalk_m`tmin_level`tmax_level`twhy_closed`treason`ttour_xp_per_hour`ttour_kills_per_hour`ttour_stops`ttour_slots`ttour_walk_m`ttour_round_s`ttour_reason")
    $r = 0
    foreach ($d in @($open) + @($shut)) {
        $r++
        $l = Lands $d
        $tsv.Add(@($r, $d.open_to_her, $d.name, $d.id, $d.landblock, [math]::Round($d.xp_per_hour), (Fact $d.reason $reFights), $l.LandMin, $l.LandMax, $l.DefenceMin, $l.DefenceMax, (Fact $d.reason $reNotice), (Fact $d.reason $rePack),
            (Fact $d.reason $reBusy), (Fact $d.reason $reWalk), $d.min_entry_level, $d.max_entry_level, $d.why_closed, $d.reason,
            [math]::Round($d.tour_xp_per_hour), $d.tour_kills_per_hour, $d.tour_stops, $d.tour_slots, $d.tour_walk_metres, $d.tour_round_seconds, $d.tour_reason) -join "`t")
    }
    $tsv | Set-Content (Join-Path $viewDir 'fit.tsv')

    # Share the world scan with the launcher without granting any new permissions.
    # Keep suggestions commented out. Entry, approach and walk proofs are checked separately.
    $suggestions = @(
        '[Grounds]'
        '; Route checks are still required. Uncomment only the areas you want to allow in the character file.'
        foreach ($d in $open) {
            if ($d.id -match '^[a-z0-9]+(-[a-z0-9]+)*-[0-9a-f]{4}$') {
                '; auto-{0} = auto  ; {1} ({2:N0} XP/h before travel)' -f $d.id, $d.name, (Pays $d)
            }
        }
    )
    $suggestions | Set-Content (Join-Path $viewDir 'discovered-grounds.ini')

    $standLine = if ($stand.Count) { ($stand -join ' ') } else { 'none: her sheet as last saved' }
    if ($rankLevel -ne [int]$sheet.level) { $standLine += "; ranked at level $rankLevel (her sheet's is $($sheet.level))" }
    $md = [System.Collections.Generic.List[string]]::new()
    $md.Add("# Where $whoName can hunt (level $rankLevel)")
    $md.Add('')
    $md.Add("Worked out $((Get-Date).ToUniversalTime().ToString('yyyy-MM-dd HH:mm')) UTC by tools\dungeon-fit.ps1 (docs/dungeon-fit.md). Stand-ins: $standLine.")
    $md.Add("Packs judged by: $(if ($Rating) { 'the rating (docs/rating.md: closed form, no fight played; safe when the chance her loss reaches her health, with the heals her mana pays, is at most 1 in 100). Its distance from the simulator is the accuracy table of docs/rating.md' } elseif ($BoltsOnly) { 'the bolts-only race (no heal, no mana count; 1 death in 200 fights at most)' } else { "$HealedFights fights with her heals at each size (her own rules: heals, drains, the stamina-to-mana dance, mana counted); safe when at most 1 fight in 100 is not won" }).")
    $md.Add("Quests counted as letting her in: $(if (@($sheet.portal_quests).Count) { @($sheet.portal_quests) -join ', ' } else { 'none' }).")
    if ($reused) { $md.Add("Her fight numbers reused (-Nearest): $reused.") }
    $md.Add('')
    $md.Add('These estimates cover fights and movement inside each dungeon. Before departure the live selector checks the allowed areas, verifies the route and accounts for travel time.')
    if (-not $Rating -and -not $BoltsOnly) {
        $md.Add('The healed fights use live recovery and pull rules. A pack must also pass the live safety check. Known grounds use the live choice of targets.')
    }
    $md.Add('')
    $md.Add("## The $([math]::Min($Top, $open.Count)) best of the $($open.Count) dungeon candidates before travel")
    $md.Add('')
    $md.Add('| # | Dungeon | XP an hour at its best spot | XP an hour walking its round | What she fights from the spot | Her bolts land (its Magic Defense) | Largest pack | Busy | Walk in | Way in |')
    $md.Add('|---|---|---|---|---|---|---|---|---|---|')
    $i = 0
    foreach ($d in $open | Select-Object -First $Top) {
        $i++
        $low = if ($d.min_entry_level) { $d.min_entry_level } else { 0 }
        $high = if ($d.max_entry_level) { " to $($d.max_entry_level)" } else { '+' }
        $way = if ($d.min_entry_level -or $d.max_entry_level) { "level $low$high" } else { 'any level' }
        $rate = '{0:N1}' -f ($d.xp_per_hour / 1e6)
        $round = if ($d.tour_stops -gt 1) { "$('{0:N1}' -f ($d.tour_xp_per_hour / 1e6)) M ($($d.tour_stops) stops, $($d.tour_slots) slots, $('{0:N0}' -f $d.tour_walk_metres) m)" } else { 'no round beats the spot' }
        $cells = @($i, "$($d.name) (0x$($d.landblock))", "$rate M", $round, (Fact $d.reason $reFights), (Lands $d).Cell, (Fact $d.reason $rePack), (Fact $d.reason $reBusy), ((Fact $d.reason $reWalk) + ' m'), $way)
        $md.Add('| ' + ($cells -join ' | ') + ' |')
    }
    $md.Add('')
    # The rooms of the listed dungeons that only a door she cannot open leads to: left out of their spots and rounds above.
    $locked = @($open | Select-Object -First $Top | Where-Object { $_.PSObject.Properties['behind_doors'] -and $_.behind_doors })
    if ($locked.Count) {
        $md.Add('## Behind a locked door')
        $md.Add('')
        foreach ($d in $locked) {
            $b = $d.behind_doors
            $who = @(@($b.kinds) | ForEach-Object { "$($_.slots) $($_.name)" }) -join ', '
            $md.Add("- $($d.name) (0x$($d.landblock)): $($b.cells) rooms$(if ($who) { ", with $who," } else { ', with no spawn,' }) left out. $(@(@($b.doors) | ForEach-Object { $_.how }) -join '. ').")
        }
        $md.Add('')
    }
    $md.Add("## Shut to her, best first (what they would pay her if she could get in)")
    $md.Add('')
    $md.Add('| Dungeon | XP an hour at its best spot | XP an hour walking its round | Her bolts land (its Magic Defense) | Why shut |')
    $md.Add('|---|---|---|---|---|')
    foreach ($d in $shut | Select-Object -First 15) {
        $rate = '{0:N1}' -f ($d.xp_per_hour / 1e6)
        $round = if ($d.tour_stops -gt 1) { "$('{0:N1}' -f ($d.tour_xp_per_hour / 1e6)) M" } else { '' }
        $md.Add('| ' + (@("$($d.name) (0x$($d.landblock))", "$rate M", $round, (Lands $d).Cell, $d.why_closed) -join ' | ') + ' |')
    }
    $md.Add('')
    $md.Add('## What the numbers are')
    $md.Add('')
    $md.Add('- The spot''s figure is the experience an hour she makes standing at that dungeon''s best spot: fighting what reaches her there, recovering, and looting between kills (the spot ranking, docs/dungeon-maps.md).')
    $md.Add('- The round''s figure is what she makes walking from stop to stop over the dungeon''s safe places, at her run, each slot killed when it is back (docs/dungeon-fit.md, "The tour"). The dungeons are listed by the higher of the two.')
    $md.Add('- Buffing and town trips are in neither figure. The seconds between kills are one live run''s measure (docs/dungeon-fit.md, "Between kills").')
    $md.Add('- A dungeon is listed only when she survives the walk in and every pack at the spot under the rule above, every shot in line from it included, and a portal lets her in at her level with the quests above.')
    $md.Add("- Her bolts land: the share of her bolts that each kind at the best spot does not resist, lowest to highest, with the kinds' Magic Defense (MD) against her War Magic $(if ($herWar) { $herWar } else { '(not in the sheet)' }) (ACE's resist roll, WorldObject_Magic.cs MagicDefenseCheck). The resisted bolts are already counted in the XP an hour; fizzles are apart.")
    $md.Add("- Sources: her numbers, $($kills.source); the packs, $(if (Test-Path $packsFile) { (Get-Content $packsFile -Raw | ConvertFrom-Json).source } else { 'none fought' }); the ranking, world walk spots --spots-out --level=$rankLevel (SpotRanking) over the maps $mapsDir.")
    foreach ($line in @($lastSpots)) { if ($line) { $md.Add("- The pack rule (PackTick.Bursts: every mix that can come back at once): $line.") } }
    foreach ($line in @($lastPace)) { if ($line) { $md.Add("- Her pace: $line.") } }
    foreach ($line in @($lastDoors)) { if ($line) { $md.Add("- The doors: $line.") } }
    if (@($kills.her_restored).Count) { $md.Add("- TODO(fight-sim-her-drift): $(@($kills.her_restored).Count) creatures left her changed after their fights; she was restored afresh for the next (kills.json, her_restored).") }
    $md.Add("- Files: discovered-grounds.ini (candidate settings), fit.tsv (every dungeon that pays, open first), spots\best-spots.json (each dungeon's ten best spots), spots\*.svg (the best $SvgTop open dungeons, her spots drawn), kills.json, packs.json, sheet.json.")
    $md | Set-Content (Join-Path $viewDir 'fit.md')

    [ordered]@{ character = $sheet.character; level = $rankLevel; sheet_level = $sheet.level; stand_ins = $standLine; reused = $reused; model = $model; run_key = $runKey; fight_code = $fightKey; maps = $mapsDir; finished_utc = (Get-Date).ToUniversalTime().ToString('o'); seconds = [math]::Round($clock.Elapsed.TotalSeconds); steps = $steps } |
        ConvertTo-Json -Depth 5 | Set-Content (Join-Path $viewDir 'manifest.json')
    $index = Join-Path $CacheRoot 'index.tsv'
    $line = @((Get-Date).ToUniversalTime().ToString('yyyy-MM-dd HH:mm'), $sheet.character, $rankLevel, $model, $standLine, $viewDir,$(if ($open.Count) { $open[0].name } else { '' }), $(if ($open.Count) { [math]::Round((Pays $open[0])) } else { 0 }), $open.Count) -join "`t"
    if (-not (Test-Path $index)) { "utc`tcharacter`tlevel`tmodel`tstand_ins`tfolder`tbest_open`tbest_xp_per_hour`topen_paying" | Set-Content $index }
    Add-Content $index $line

    Say "done: $($open.Count) candidates before travel; the best: $(if ($open.Count) { "$($open[0].name), $('{0:N1}' -f ((Pays $open[0]) / 1e6)) M XP an hour" } else { 'none' })"
    Say "report: $(Join-Path $viewDir 'fit.md')"
}
finally { $runLock.Dispose() }

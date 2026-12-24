<#
.SYNOPSIS
    Builds Dora, the live test character, and runs one test on her in a 1920x1080 window.

.DESCRIPTION
    Dora lives alone on the account dora (docs/session.md section 219). This script:
      1. builds her: the headless host's --scenario=dora-build grants a build file grown to -Level (re-creating her when she is not that build), or loads a character file (-FromFile, -CopyOf), runs her own buff pass and writes her sheets to cache\dora\sheet;
      2. runs one test in the game's window, with the view and the HUD of Qwinnie's watched run: -Hunt (the autopilot on a ground), -Walk (the way in to a ground), -QuestWalk (one quest's errand) or -Order (any line
         of docs\commands.md), given to her steer desk (cache\avatar\dora) once she is in the world; or -OwnMinutes, her own ladder with no order (the way to see her switch ground by herself, with -Rating on);
      3. stops her through her stop file when the test's order has ended.
    She may share Qwinnie's ground (the owner, 2026-12-02). Everything is logged under cache\dora\<tag>. It never starts or stops the backend. Without a character file nothing
    here visits the buff bot; a load whose source file asks him for buffs does the same, by tells from her own account, and never banks with him (the owner, 2026-12-10).

.PARAMETER Level
    The level she is built to (1 to the top of the ladder of the kind her settings file names: plays_as).

.PARAMETER Build
    The build file (the dungeon fit's format); default: the model climber's starting attributes.

.PARAMETER CopyOf
    A character's name: it is saved to a character file (tools\character-file.ps1 save: read-only SELECTs, cache\characters\<name>-<UTC stamp>.json) and that file is loaded as Dora, as -FromFile does (the owner, 2026-12-10;
    docs/character-file.md): one path, no second copy routine. Implies -Fresh; refused with -Level, -Build, -SkipBuild, -Settings and -FromFile.

.PARAMETER FromFile
    Also accepts a saved lifestone-live-character-v1 level snapshot. Its player, inventory and wielded rows are translated in memory to a character file; the snapshot is never changed. The run's character.json contains the translated file.
    A character file (docs/character-file.md) to load as Dora: her level and experience, innate attributes, the experience on each attribute, vital and skill, her trained and specialised skills, her spellbook and none more, and every
    item of the file built from its property rows by the server mod's item build, in its pack and place, worn in its slot; what the file does not hold is cleared. The build's Done step compares her sheet and what she carries to the
    file field by field, and after the build the launcher reads her back from the shard and compares every item and every row to the file, naming each difference. Her settings file is written from the source's Autopilot-<name>.ini as
    Autopilot-Dora-copy-<name>.ini (the window changes; its play keys, plays_as the first of them, are the source's but for cheat_free and banks_with_buff_bot, which are hers; and the buff-bot lines are kept as the source has them,
    each logged; the game is not given --autopilot-buff-bot=off then, so she asks the bot for buffs as her source does, by its own word, never his bank; the owner, 2026-12-10), or, when the source has none, from her template (logged),
    with no buff bot and the kind the character file names. Implies -Fresh; refused with -Level, -Build, -SkipBuild and -Settings. With -Plan the built headless host prints the whole plan of the file (--dora-plan), with no backend.

.PARAMETER Account
    With -FromFile: the account the character is made on, dora (default) or test-tools. Another account than dora makes a new test character: -NewTestCharacter says that the owner gave the word.

.PARAMETER CharacterName
    With -FromFile: the new character's name (default Dora, whom the build replaces). Another name makes a new test character: -NewTestCharacter says that the owner gave the word. A name that is taken, or that ACE's name check
    would refuse, is renamed by the rule of tools\character-file.ps1 -Rule, and the old and new names are logged. Only the build runs on a character other than Dora (TODO(character-file-play)).

.PARAMETER NewTestCharacter
    Says that the owner gave the word, in chat, for a NEW test character (CLAUDE.md, Accounts): the load's account or name is not Dora on dora. Without it such a load is refused by name.

.PARAMETER Record
    Records her game window to <tag>\video.mp4 from her first live picture to the game's exit: ffmpeg's gfxcapture of the game window itself, never a screen region (tools\WindowCapture.psm1;
    docs/hero-video.md section 9). Her window is looked for at most 120 s; with none her stop file is written and the run fails by name. Needs a test.

.PARAMETER SkipBuild
    Run the test on her as she is.

.PARAMETER Fresh
    Delete the live Dora and build a new one, whatever she is.

.PARAMETER Hunt
    A ground's key: the order 'hunt <ground> minutes <HuntMinutes>'.

.PARAMETER Walk
    A ground's key: the way in to it, ended by her first kill there (TODO(dora-walk-route): the desk has no order that only walks a route).

.PARAMETER QuestWalk
    A quest's key: the order 'quest <key>'.

.PARAMETER Order
    Any other order line, as tools\order.ps1 takes it.

.PARAMETER ServeMinutes
    Serve a model's orders through the MCP for this many minutes: no order is given; the model queues its own (a group
    of hunts ending with home), and the run goes on until the minutes are over or the stop file is written. Until its
    first order is taken her own ladder plays. -Hunt and the
    other tests are refused beside it.

.PARAMETER OwnMinutes
    Her own ladder with no order, for this many minutes from her first live picture; then her stop file is written.

.PARAMETER Rating
    The game's --rating-in-play: report or on (default: not passed, off). With on she switches ground by herself at a departure from town (docs/rating.md, "In play").

.PARAMETER GroundsDir
    A folder of generated grounds, as tools\auto-ground.ps1 names it (cache/auto-ground/<character>/<cache key>), under this checkout or the main one. The game gets its full path as
    --autopilot-grounds-dir, and -Hunt and -Walk may then name a ground of it whose proof stands. Default none: only hand-written grounds.

.PARAMETER LandGraph
    The world routes file the game's walks plan on (--autopilot-land-graph), under this checkout or the main one; the game gets its full path. Grounds whose walks were proved on the land graph
    (tools\auto-ground.ps1 -LandGraph) need it: the game refuses them without it. Default none.

.PARAMETER Hop
    With -Hunt or -Walk: the build places her at the ground's arrival (the server mod's place verb), so the test starts there. With -GroundsDir the ground may be a generated one: the build reads it
    from the folder (--dora-grounds-dir).

.PARAMETER FullScreen
    Her window fills the screen at the screen's own resolution (tools\play.ps1 -FullScreen). Without it, -Resolution or her settings file's pc_window or mac_window decides, else 1920x1080; given, it overrides the file, logged.

.PARAMETER Resolution
    Her window's size, WxH: overrides her settings file's window, logged. Not with -FullScreen.

.PARAMETER UiScale
    The retail UI's whole-number scale, 1 to 16 (--ui-scale): overrides her settings file's pc_ui_scale or mac_ui_scale, logged.

.PARAMETER Settings
    Which of her settings files the game reads (--settings=<name>: Autopilot-<name>.ini in her slot's user data; default Autopilot-Dora.ini).

.PARAMETER System
    Which system's [Display] values are read, pc or mac (default: the machine's own; for the tests).

.PARAMETER Graphics
    high: before the game starts, her UserPreferences.ini gets the top texture detail, anisotropic filtering and the VeryHigh draw distance (Get-DoraGraphics); the rest of the file is kept. A thin override of her settings
    file's graphics, which the game applies at its start (graphics = high sets the same four values; graphics = default leaves the file, so these stand). Default: her settings file decides.

.PARAMETER HuntMinutes
    The hunt's minutes of fight time (default 30).

.PARAMETER TimeoutSeconds
    The game's hard stop in seconds. Default: four times the hunt's fight minutes plus half an hour (2.5 h for 30
    minutes): a low-level character's rests and trips can take longer than the fight itself (live 2026-11-30, abode-30-b:
    1,680 of 1,800 fight seconds by the old 3,600 s stop).

.PARAMETER BuildTimeoutSeconds
    The build's hard stop (default 1800).

.PARAMETER BindSavedSeconds
    How long the build's check of her saved bind asks the shard again while ACE's save is not in (default 30).

.PARAMETER Tag
    The run's folder name under cache\dora (default dora-<UTC time>). An existing folder is refused.

.PARAMETER LeaveByRecall
    Pass --leave-by-recall=on: a generated ground she leaves only by Lifestone Recall may be hunted (docs/session.md section 217.4, "Leaving by recall"). Without it the launcher refuses such a ground by name.

.PARAMETER OutfitScore
    The game's --outfit-score: report or on (default: not passed, the game's own default, on). Her gear ranked by her experience an hour with a survival floor (docs/rating.md section 12).

.PARAMETER OutfitSearch
    The game's --outfit-search: report or on (default: not passed, the game's own default, on). Whole outfits planned at the town visit; needs -OutfitScore.

.PARAMETER GearKeep
    The game's --gear-keep: report or on (default: not passed, the game's own default, on). What she banks, stores and sells is the outfit keep's; needs -OutfitSearch.

.PARAMETER GameOption
    Other game options, each --<name>=<value>, appended to the game's arguments in the order given, for a rule with no switch here. Refused by name: a malformed entry, a space in a value, an option
    this launcher sets (its switch is named where it has one), the same option twice, and an option the game does not register. From pwsh -File a list may be one word joined by commas.

.PARAMETER AllowStaleBuild
    Run the builds in place even when they were not built from this checkout (an older build run on purpose, to see a fault on the code before its fix). Without it the launcher refuses a stale
    headless host or game by name (stale-build) before anything starts (docs/development.md, "The build stamp").

.PARAMETER Plan
    Prints the command lines and the refusals, and runs nothing.

.EXAMPLE
    pwsh -File tools\dora.ps1 -Level 40 -Hunt tusker-barracks -Plan

.EXAMPLE
    pwsh -File tools\dora.ps1 -CopyOf Qwinnie -Hunt tusker-armory -Record

.EXAMPLE
    pwsh -File tools\dora.ps1 -Level 40 -Hunt tusker-barracks -GameOption '--walk-group=report','--autopilot-town-sale=report'
#>
[CmdletBinding()]
param(
    [ValidateRange(0, 275)] [int] $Level = 0,
    [string] $Build = '',
    [ValidatePattern('^([A-Za-z][A-Za-z0-9 ''-]{0,31})?$')] [string] $CopyOf = '',
    [string] $FromFile = '',
    [ValidateSet('dora', 'test-tools')] [string] $Account = 'dora',
    [ValidatePattern('^([A-Za-z][A-Za-z0-9 ''-]{0,31})?$')] [string] $CharacterName = '',
    [switch] $NewTestCharacter,
    [switch] $Record,
    [switch] $SkipBuild,
    [switch] $Fresh,
    [ValidatePattern('^([a-z0-9]+(-[a-z0-9]+)*)?$')] [string] $Hunt = '',
    [ValidatePattern('^([a-z0-9]+(-[a-z0-9]+)*)?$')] [string] $Walk = '',
    [ValidatePattern('^([a-z0-9]+(-[a-z0-9]+)*)?$')] [string] $QuestWalk = '',
    [string] $Order = '',
    [switch] $Hop,
    [switch] $FullScreen,
    [ValidatePattern('^(\d+x\d+)?$')] [string] $Resolution = '',
    [ValidateRange(0, 16)] [int] $UiScale = 0,
    [ValidatePattern('^([A-Za-z0-9][A-Za-z0-9_-]{0,63})?$')] [string] $Settings = '',
    [ValidateSet('', 'pc', 'mac')] [string] $System = '',
    [ValidateSet('', 'high')] [string] $Graphics = '',
    [ValidateRange(1, 1440)] [int] $HuntMinutes = 30,
    [ValidateRange(0, 1440)] [int] $OwnMinutes = 0,
    [ValidateRange(0, 1440)] [int] $ServeMinutes = 0,
    [ValidateSet('', 'report', 'on')] [string] $Rating = '',
    [ValidatePattern('^[A-Za-z0-9_./\\:~\-]*$')] [string] $GroundsDir = '',
    [ValidatePattern('^[A-Za-z0-9_./\\:~\-]*$')] [string] $LandGraph = '',
    [ValidateRange(0, 604800)] [int] $TimeoutSeconds = 0,
    [ValidateRange(60, 7200)] [int] $BuildTimeoutSeconds = 1800,
    [ValidateRange(0, 600)] [int] $BindSavedSeconds = 30,
    [ValidatePattern('^([A-Za-z0-9][A-Za-z0-9_.-]{0,63})?$')] [string] $Tag = '',
    [switch] $AllowStaleBuild,
    [switch] $LeaveByRecall,
    [ValidateSet('', 'report', 'on')] [string] $OutfitScore = '',
    [ValidateSet('', 'report', 'on')] [string] $OutfitSearch = '',
    [ValidateSet('', 'report', 'on')] [string] $GearKeep = '',
    [string[]] $GameOption = @(),
    [switch] $Plan
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$pwshExe = (Get-Process -Id $PID).Path
Import-Module (Join-Path $PSScriptRoot 'lib/Toolchain.psm1') -Force -DisableNameChecking
Import-Module (Join-Path $PSScriptRoot 'lib/Dora.psm1') -Force -DisableNameChecking
Import-Module (Join-Path $PSScriptRoot 'lib/GameOption.psm1') -Force -DisableNameChecking
Import-Module (Join-Path $PSScriptRoot 'lib/AutopilotSettings.psm1') -Force -DisableNameChecking
Import-Module (Join-Path $PSScriptRoot 'lib/CharacterFile.psm1') -Force -DisableNameChecking
# CLAUDE.md, "Machine safety": every dotnet process gets these, and the per-user SDK need not be on PATH.
$env:DOTNET_ROOT = Find-LifestoneDotnetRoot
$env:PATH = "$env:DOTNET_ROOT$([IO.Path]::PathSeparator)$env:PATH"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'; $env:DOTNET_NOLOGO = '1'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'; $env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'

function Stop-Dora([string] $Why) { Write-Host "[dora] REFUSED: $Why"; exit 1 }

$tests = @(@($Hunt, $Walk, $QuestWalk, $Order, $(if ($OwnMinutes) { 'own' }), $(if ($ServeMinutes) { 'serve' })) | Where-Object { $_ })
if ($tests.Count -gt 1) { Stop-Dora 'one test a run: give one of -Hunt, -Walk, -QuestWalk, -Order, -OwnMinutes and -ServeMinutes' }
if ($SkipBuild -and $tests.Count -eq 0) { Stop-Dora '-SkipBuild with no test leaves nothing to do' }
if ($CopyOf -and $FromFile) { Stop-Dora '-CopyOf saves a character to a file and loads it; -FromFile loads a file already saved: give one of them' }
$loading = [bool]($CopyOf -or $FromFile)
if ($loading -and ($Level -gt 0 -or $Build -or $SkipBuild -or $Settings)) { Stop-Dora '-CopyOf and -FromFile build her to the file''s level, attributes and settings: -Level, -Build, -SkipBuild and -Settings are refused beside them' }
if ($CopyOf -and $CopyOf -ieq 'Dora') { Stop-Dora '-CopyOf names the character she is a copy of: not Dora herself' }
$asName = if ($CharacterName) { $CharacterName } else { 'Dora' }
$isDora = ($Account -eq 'dora' -and $asName -ceq 'Dora')
if (-not $loading -and -not $isDora) { Stop-Dora '-Account and -CharacterName name another character than Dora on dora: that is a load of a character file (-FromFile)' }
if (-not $isDora -and -not $NewTestCharacter) { Stop-Dora "a load as $asName on the account $Account makes a NEW test character, which is the owner's decision (CLAUDE.md, Accounts): run it only on the owner's word in chat, and give -NewTestCharacter to say so" }
if (-not $isDora -and $tests.Count -gt 0) { Stop-Dora 'a test runs on Dora only: a load as another character is the build alone (TODO(character-file-play): her window, steer desk and status are Dora''s)' }
if ($Record -and $tests.Count -eq 0) { Stop-Dora '-Record records her test: give one of -Hunt, -Walk, -QuestWalk, -Order, -OwnMinutes and -ServeMinutes' }
if (-not $SkipBuild -and -not $loading -and $Level -lt 1) { Stop-Dora 'the build needs -Level (or give -SkipBuild to test her as she is)' }
if ($SkipBuild -and ($Fresh -or $Build -or $Hop)) { Stop-Dora '-Fresh, -Build and -Hop are the build''s: they are refused with -SkipBuild' }
if ($Hop -and -not ($Hunt -or $Walk)) { Stop-Dora '-Hop places her at a ground''s arrival: it needs -Hunt or -Walk (TODO(dora-hop-quest): a quest walk has no one start to hop to)' }
if ($Order -and $Order -notmatch '^[A-Za-z0-9 ,_.:-]{1,200}$') { Stop-Dora '-Order is one order line of docs\commands.md (letters, digits, spaces and , _ . : -)' }
if ($Build) {
    $buildPath = if ([IO.Path]::IsPathRooted($Build)) { $Build } else { Join-Path $repoRoot $Build }
    if (-not (Test-Path -LiteralPath $buildPath)) { Stop-Dora "-Build: no file $Build" }
}

if ($TimeoutSeconds -eq 0) { $TimeoutSeconds = if ($ServeMinutes) { ($ServeMinutes * 60) + 1800 } elseif ($OwnMinutes) { ($OwnMinutes * 60) + 1800 } else { ($HuntMinutes * 60 * 4) + 1800 } }
if (-not $Tag) { $Tag = 'dora-' + [datetime]::UtcNow.ToString('yyyyMMdd-HHmmss') }
$outDir = Join-Path $repoRoot "cache/dora/$Tag"
# -GroundsDir: the folder of generated grounds, under this checkout or the main one (cache\ is the main checkout's); the game gets its full path.
$mainRoot = Get-LifestoneMainCheckout -RepoRoot $repoRoot
if (-not $mainRoot) { $mainRoot = $repoRoot }
$groundsFull = ''
if ($GroundsDir) {
    $tried = @(if ([IO.Path]::IsPathRooted($GroundsDir)) { $GroundsDir } else { (Join-Path $repoRoot $GroundsDir), (Join-Path $mainRoot $GroundsDir) })
    $groundsFull = [string](@($tried | Where-Object { Test-Path -LiteralPath $_ -PathType Container } | ForEach-Object { [IO.Path]::GetFullPath($_) }) | Select-Object -First 1)
    if (-not $groundsFull) { Stop-Dora "-GroundsDir: no folder $GroundsDir (a folder of generated grounds, as tools\auto-ground.ps1 names it: cache/auto-ground/<character>/<cache key>)" }
    if ($groundsFull -match '\s') { Stop-Dora "-GroundsDir: '$groundsFull' holds a space, and the game's arguments are split at spaces" }
}
$landGraphFull = ''
if ($LandGraph) {
    $tried = @(if ([IO.Path]::IsPathRooted($LandGraph)) { $LandGraph } else { (Join-Path $repoRoot $LandGraph), (Join-Path $mainRoot $LandGraph) })
    $landGraphFull = [string](@($tried | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | ForEach-Object { [IO.Path]::GetFullPath($_) }) | Select-Object -First 1)
    if (-not $landGraphFull) { Stop-Dora "-LandGraph: no file $LandGraph (the world routes file the world walk's graph verb writes)" }
    if ($landGraphFull -match '\s') { Stop-Dora "-LandGraph: '$landGraphFull' holds a space, and the game's arguments are split at spaces" }
}
$profilesDir = Join-Path $repoRoot 'src\Lifestone.Client\Session\Grounds\profiles'
# -CopyOf and -FromFile: one path. -CopyOf saves the source to a character file by read-only SELECTs (the backend's state is only read, never changed) and loads that file; -FromFile loads one already saved.
$copy = $null   # the character file's object (Read-CharacterFile)
$playTemplate = Join-Path $PSScriptRoot 'templates/Autopilot-Dora.ini'   # her first file: who she is with no source (plays_as, cheat_free, banks_with_buff_bot, endurance_for_coordination, look); tests\Lifestone.Client.Tests pins it to AutopilotSettingsFile.FirstTestClimberText
$copyNotes = [System.Collections.Generic.List[string]]::new()
$copyJson = ''
$finalName = $asName
$useBot = $false
$readShard = $null
if ($loading) {
    Import-Module (Join-Path $PSScriptRoot 'lib/Climb.psm1') -Force -DisableNameChecking
    if ($CopyOf -or -not $isDora -or -not $Plan) { # the plan of a file for Dora reads no database
        $runtime = Find-LifestoneServerRuntime -RepoRoot $repoRoot
        Import-Module (Join-Path (Split-Path -Parent $runtime) 'lib/LifestoneServer.psm1') -Force -DisableNameChecking
        $cfg = Get-LsConfig
        $readShard = { param($sql) Invoke-LsSql -Cfg $cfg -Cnf $cfg.AceCnf -Database 'ace_shard' -Sql $sql -AllowFailure -TimeoutSec 60 }
    }
    if ($CopyOf) {
        # Save: the whole of the source, read only, to the default file (cache\characters, never committed); then load that file.
        try { $sheet = Read-CharacterSheet -Name $CopyOf -Invoke $readShard } catch { Stop-Dora "-CopyOf ${CopyOf}: $($_.Exception.Message)" }
        $savedFile = New-CharacterFile -Sheet $sheet -Commit ([string](& git -C $repoRoot rev-parse HEAD)).Trim()
        $FromFile = Get-CharacterFileDefaultPath -RepoRoot $repoRoot -Name $CopyOf
        $copyNotes.Add("copy: read $CopyOf from the shard's tables $((Get-CharacterFileTables) -join ', ') (SELECTs only)")
        if ($Plan) { $copy = (ConvertTo-CharacterFileJson -File $savedFile) | ConvertFrom-Json -AsHashtable -Depth 32; $copyNotes.Add("copy: -Plan: would save $CopyOf to $FromFile") }
        else {
            New-Item -ItemType Directory -Force -Path (Split-Path -Parent $FromFile) | Out-Null
            Set-Content -LiteralPath $FromFile -Value (ConvertTo-CharacterFileJson -File $savedFile) -Encoding utf8NoBOM
            $copyNotes.Add("copy: saved $CopyOf to $FromFile, then loaded as a file")
        }
    }
    if (-not $copy) {
        $fromPath = if ([IO.Path]::IsPathRooted($FromFile)) { $FromFile } else { Join-Path $repoRoot $FromFile }
        try { $copy = Read-CharacterFile -Path $fromPath } catch { Stop-Dora "-FromFile: $($_.Exception.Message)" }
        $FromFile = $fromPath
    }
    foreach ($line in (Format-CharacterFileSummary -File $copy)) { $copyNotes.Add($line) }
    $sourceName = [string]$copy['source']['name']
    $Level = [int]$copy['sheet']['level']
    $Fresh = [switch]$true
    # The new character's name: Dora (whom the build replaces), or the rule's (tools\character-file.ps1 -Rule): taken or refused by ACE's name check, renamed, both names logged.
    if (-not $isDora) {
        $isTaken = { param($n) $r = & $readShard (Get-CharacterNameTakenSql -Name $n); if ($r.ExitCode -ne 0) { throw "the shard could not be read for a name: $("$($r.StdErr)".Trim())" }; [int]("$($r.StdOut)".Trim()) -gt 0 }
        $isCreature = { param($n) $r = Invoke-LsSql -Cfg $cfg -Cnf $cfg.AceCnf -Database 'ace_world' -Sql (Get-CharacterNameCreatureSql -Name $n) -AllowFailure -TimeoutSec 60; if ($r.ExitCode -ne 0) { throw "the world database could not be read for a name: $("$($r.StdErr)".Trim())" }; [int]("$($r.StdOut)".Trim()) -gt 0 }
        try { $named = Resolve-CharacterName -Wanted $asName -IsTaken $isTaken -IsCreatureName $isCreature -Replacing $(if ($Account -eq 'dora') { 'Dora' } else { '' }) } catch { Stop-Dora $_.Exception.Message }
        $finalName = $named.Name
        foreach ($why in $named.Reasons) { $copyNotes.Add("name: not taken: $why") }
        $copyNotes.Add("name: asked '$asName', the character is named '$finalName'$(if ($named.Renamed) { ' (renamed by the rule: tools\character-file.ps1 -Rule)' } else { '' })")
    }
    else { $copyNotes.Add("name: Dora, whom the build replaces (her old copy is deleted and purged once the new one is in the world)") }
    $copyJson = "cache/dora/$Tag/character.json"
    $safeName = ($sourceName -replace '[^A-Za-z0-9]', '-')
    $sourceIni = Join-Path (Get-ClimbUserDataFolder -RepoRoot $mainRoot) "Autopilot-$sourceName.ini"
    $fromSource = Test-Path -LiteralPath $sourceIni -PathType Leaf
    if ($fromSource) { $iniText = Get-Content -LiteralPath $sourceIni -Raw; $iniLabel = $sourceName }
    else { $iniText = Get-Content -LiteralPath $playTemplate -Raw; $iniLabel = 'her template'; $copyNotes.Add("copy settings: no settings file of $sourceName ($sourceIni): her template tools\templates\Autopilot-Dora.ini is used, with no buff bot") }
    $copySettings = New-CharacterFileSettings -Text $iniText -Source $iniLabel
    # She plays as the source does, and is still the test character: the cheat-free guards are off and she never banks with the buff bot, whatever the source's file says.
    try { $play = Get-DoraCopyPlayKeys -Template $playTemplate -SourceFile $(if ($fromSource) { Read-AutopilotSettingsFile -Path $sourceIni }) -PlaysAs ([string]$copy['source']['playsAs']) -Source $sourceName } catch { Stop-Dora $_.Exception.Message }
    $copySettings.Text = Set-DoraPreferences -Text $copySettings.Text -Section 'Settings' -Values $play.Keys
    $copySettings.Changes = @($copySettings.Changes) + @($play.Lines)
    # The source was created in the buff bot's skill order unless its file turns him off (Get-ClimbCommands, tools\lib\Climb.psm1): the load is created the same way. A source with no file of its own has no bot.
    $useBot = [bool]($fromSource -and $copySettings.BuffBot)
    $copyNotes.Add("copy: created in the $(if ($useBot) { 'buff bot''s' } else { 'no-bot' }) skill order, as $sourceName's file has buff_bot")
    $Settings = "Dora-copy-$safeName"
    $keptLines = @($copySettings.Changes | Where-Object { $_.Contains(' kept (') }).Count
    $copyNotes.Add("copy settings: Autopilot-$Settings.ini from $iniLabel`: $($copySettings.Changes.Count - $keptLines) line(s) changed, $keptLines buff-bot line(s) kept")
    foreach ($change in $copySettings.Changes) { $copyNotes.Add("copy settings: $change") }
    # -Plan writes nothing in her user data: the file is read back from a scratch copy, which is then removed.
    $copySettingsPath = Join-Path (Split-Path -Parent (Get-DoraPreferencesPath -RepoRoot $repoRoot)) "Autopilot-$Settings.ini"
    $copyWriteTo = if ($Plan) { Join-Path ([IO.Path]::GetTempPath()) "lifestone-dora-plan-$PID.ini" } else { $copySettingsPath }
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $copyWriteTo) | Out-Null
    Set-Content -LiteralPath $copyWriteTo -Value $copySettings.Text -NoNewline -Encoding utf8NoBOM
    foreach ($note in $copyNotes) { Write-Host "[dora] $note" }
}
if ($Resolution -and $FullScreen) { Stop-Dora '-FullScreen draws at the screen''s own size: give it or -Resolution, not both' }
# Her settings file (docs/session.md section 220) beside her UserPreferences.ini: its [Settings] and [Display] decide where no switch of this launcher was given.
$settingsPath = Join-Path (Split-Path -Parent (Get-DoraPreferencesPath -RepoRoot $repoRoot)) "Autopilot-$(if ($Settings) { $Settings } else { 'Dora' }).ini"
if (-not $loading) {
    # The game plays her by her file, and its level up job stops by name unless the file says plays_as = climber: her play keys are put there before it starts (her template when she has no file).
    if ($Settings -and -not (Test-Path -LiteralPath $settingsPath -PathType Leaf)) { Stop-Dora "-Settings $Settings`: no file $settingsPath (the game would write a first file in its place)" }
    try { $play = Set-DoraPlayKeys -Path $settingsPath -Template $playTemplate -PlanOnly:$Plan } catch { Stop-Dora $_.Exception.Message }
    foreach ($line in $play.Lines) { Write-Host "[dora] $line" }
}
$settingsFile = Read-AutopilotSettingsFile -Path $(if ($loading) { $copyWriteTo } else { $settingsPath })
if ($loading -and $Plan) { Remove-Item -LiteralPath $copyWriteTo -Force; $settingsFile.Path = $settingsPath }
if ($Settings -and -not $settingsFile.Found) { Stop-Dora "-Settings $Settings`: no file $settingsPath (the game would write a first file in its place)" }
# The headless build has no store for her settings file: it reads the one the game plays her by (--settings-file, its repository-relative path).
$playFile = [IO.Path]::GetRelativePath($repoRoot, $settingsPath).Replace('\', '/')
$systemWord = if ($System) { $System } else { Get-AutopilotSettingsSystem }
Write-Host "[dora] settings file: $settingsPath $(if ($settingsFile.Found) { "(its [Settings] and [Display] decide where no switch was given; system $systemWord)" } else { '(none yet: the launcher''s own switches; the game writes her first file)' })"
$GameOption = @(Split-GameOptionList -GameOption $GameOption)
$commands = Get-DoraCommands -Rating $Rating -GroundsDir $groundsFull -LandGraph $landGraphFull -Level $Level -Build $Build -CharacterFile $copyJson -KeepSourceBuffBot:$useBot -Account $Account -CharacterName $finalName -Fresh:$Fresh -Hunt $Hunt -Walk $Walk -QuestWalk $QuestWalk -Order $Order -Hop:$Hop -HuntMinutes $HuntMinutes -TimeoutSeconds $TimeoutSeconds -SessionsDir "cache/dora/$Tag/sessions" -FullScreen:$FullScreen `
    -Resolution $Resolution -UiScale $UiScale -File $settingsFile -System $systemWord -Settings $Settings -SettingsFile $playFile -AllowStaleBuild:$AllowStaleBuild -LeaveByRecall:$LeaveByRecall -OutfitScore $OutfitScore -OutfitSearch $OutfitSearch -GearKeep $GearKeep -GameOption $GameOption
if ($GameOption.Count -gt 0) {
    $why = Get-GameOptionRefusal -GameOption $GameOption -Own $commands.Own -Catalog (Get-GameCatalogOptions -RepoRoot $repoRoot) -Rule 'her build''s rules'
    if ($why) { Stop-Dora $why }
}
foreach ($note in $commands.Notes) { Write-Host "[dora] override: $note" }
if ($Graphics -and $settingsFile.Found -and $settingsFile.Display.ContainsKey('graphics')) { Write-Host "[dora] override: -Graphics $Graphics overrides $(Split-Path -Leaf $settingsPath)'s graphics = $($settingsFile.Display['graphics'])" }
$ground = [string]$commands.Ground

# A ground must be one the game knows, a hand profile or a generated ground of -GroundsDir whose proof stands.
$landblocks = @()
if ($ground) {
    $known = Get-DoraGround -Key $ground -ProfilesDir $profilesDir -GroundsDir $groundsFull
    if (-not $known.Found) { Stop-Dora "'$ground' is not a hunting ground's key (no profile $ground.json$(if ($groundsFull) { ", and no generated ground $ground\$ground.json in $groundsFull" } else { '; a generated ground needs -GroundsDir' }))" }
    if ($known.Refusal) { Stop-Dora "'$ground' is a generated ground that may not be hunted yet: $($known.Refusal)" }
    if ($known.RecallOnly.Count -gt 0 -and -not $LeaveByRecall) { Stop-Dora "'$ground' is a generated ground she leaves only by Lifestone Recall (the plate(s) $($known.RecallOnly -join ', ') stop the walk back to its arrival): give -LeaveByRecall (TODO(auto-ground-leave-by-recall))" }
    $landblocks = @($known.Landblocks)
    Write-Host "[dora] ground: $ground ($(if ($known.Generated) { "generated, from $groundsFull" } else { 'a hand profile' })), landblocks $(($landblocks | ForEach-Object { '0x{0:X4}' -f $_ }) -join ', ')"
}

Write-Host "[dora] rating in play: $(if ($Rating) { $Rating } else { 'off' })"
Write-Host "[dora] outfit: score $(if ($OutfitScore) { $OutfitScore } else { 'the game default' }), search $(if ($OutfitSearch) { $OutfitSearch } else { 'the game default' }), keep $(if ($GearKeep) { $GearKeep } else { 'the game default' })"

function Format-DoraLine([string[]] $Arguments) { return ($Arguments | ForEach-Object { if ($_ -match '\s') { '"' + $_ + '"' } else { $_ } }) -join ' ' }
Write-Host "[dora] out: $outDir"
Write-Host "[dora] step 1 build: dotnet $(Format-DoraLine $commands.Build)$(if ($SkipBuild) { '   (skipped)' })"
Write-Host "[dora] step 2 game:  pwsh $(Format-DoraLine $commands.Game)$(if ($tests.Count -eq 0) { '   (skipped: no test)' })"
Write-Host "[dora] step 2 order: $(if ($commands.OrderLine) { "tools\order.ps1 -Run dora $($commands.OrderLine)" } else { 'none' })"
# -Record: the game window itself by ffmpeg gfxcapture (tools\WindowCapture.psm1; docs/hero-video.md section 9), from her first live picture to the game's exit.
$recordWindowSeconds = 120
$recordSegmentSeconds = 600
$recordFolder = Join-Path $outDir 'record'
$ffmpegCheck = $null
if ($Record) {
    Import-Module (Join-Path $PSScriptRoot 'WindowCapture.psm1') -Force -DisableNameChecking
    $ffmpegCheck = Test-WindowCaptureFfmpeg
    if ($ffmpegCheck.Problems.Count -gt 0) { Stop-Dora ($ffmpegCheck.Problems -join '; ') }
    Write-Host "[dora] record: on, the game window whose command line holds --autopilot-climber=Dora (looked for at most $recordWindowSeconds s from her first live picture) by ffmpeg gfxcapture into $recordFolder ($recordSegmentSeconds s segments), joined to $(Join-Path $outDir 'video.mp4') at the game's exit"
}
# The run's copy of a character file: the file itself, and the load's own block (the order of her creation, the names asked and given); the file on disk is never changed.
function Set-DoraRunCopy([string] $Path) {
    $runCopy = [ordered]@{}
    foreach ($key in $copy.Keys) { $runCopy[$key] = $copy[$key] }
    $runCopy['load'] = [ordered]@{ createdWithBuffBot = $useBot; asked = $asName; name = $finalName; account = $Account; file = $FromFile }
    Set-Content -LiteralPath $Path -Value ($runCopy | ConvertTo-Json -Depth 32) -Encoding utf8NoBOM
}
if ($Plan -and $loading) {
    # The whole plan of the file is the host's, which builds it: read from the files and the dats, or refused by name as the build would refuse it. A host that is not this checkout's is not asked.
    Import-Module (Join-Path $PSScriptRoot 'lib/BuildStamp.psm1') -Force -DisableNameChecking
    $stamp = Test-LifestoneBuildStamp -RepoRoot $repoRoot -Target 'headless'
    if (-not $stamp.Ok -and -not $AllowStaleBuild) { Write-Host "[dora] host: its plan of the file is not printed: $($stamp.Refusal)" }
    else {
        $scratch = Join-Path ([IO.Path]::GetTempPath()) "lifestone-dora-plan-$PID"
        New-Item -ItemType Directory -Force -Path $scratch | Out-Null
        Push-Location $repoRoot
        try {
            Set-DoraRunCopy -Path (Join-Path $scratch 'character.json')
            Set-Content -LiteralPath (Join-Path $scratch "Autopilot-$Settings.ini") -Value $copySettings.Text -NoNewline -Encoding utf8NoBOM
            $ask = @($commands.Build | ForEach-Object { if ($_ -like '--dora-file=*') { "--dora-file=$(Join-Path $scratch 'character.json')" } elseif ($_ -like '--settings-file=*') { "--settings-file=$(Join-Path $scratch "Autopilot-$Settings.ini")" } else { $_ } }) + '--dora-plan'
            & dotnet @ask 2>&1 | ForEach-Object { Write-Host "[dora] host: $_" }
            $hostExit = $LASTEXITCODE
        }
        finally { Pop-Location; Remove-Item -LiteralPath $scratch -Recurse -Force }
        if ($hostExit -ne 0) { Stop-Dora "the host refuses the file (exit code $hostExit): its reason is above" }
    }
}
if ($Plan) { Write-Host '[dora] -Plan: nothing was started'; exit 0 }

# Her build runs the headless host with --no-build and her test the game with -NoBuild, so each build in place must be this checkout's (docs/development.md, "The build stamp").
Import-Module (Join-Path $PSScriptRoot 'lib/BuildStamp.psm1') -Force -DisableNameChecking
$buildStamps = @()
foreach ($target in @(@($(if (-not $SkipBuild) { 'headless' }), $(if ($tests.Count -gt 0) { 'game' })) | Where-Object { $_ })) {
    $stamp = Test-LifestoneBuildStamp -RepoRoot $repoRoot -Target $target
    if (-not $stamp.Ok -and -not $AllowStaleBuild) { Stop-Dora "$($stamp.Refusal) (or give -AllowStaleBuild)" }
    $buildStamps += "${target}_build=$($stamp.Build)$(if (-not $stamp.Ok) { "(stale,checkout=$($stamp.Tree),allowed)" })"
}

if (Test-Path -LiteralPath $outDir) { Stop-Dora "$outDir exists; pick another -Tag" }
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
$log = Join-Path $outDir 'dora.log'
function Write-Dora([string] $Line) {
    $stamped = "$([datetime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ')) $Line"
    Write-Host $stamped
    Add-Content -LiteralPath $log -Value $stamped -Encoding utf8
}

# The backend is the lead's: read its state, never start or stop it.
$runtime = Find-LifestoneServerRuntime -RepoRoot $repoRoot
Import-Module (Join-Path (Split-Path -Parent $runtime) 'lib/LifestoneServer.psm1') -Force -DisableNameChecking
$cfg = Get-LsConfig
$state = Get-LsBackendState $cfg
if (-not ([bool]$state.Ace -and [bool]$state.ModReady)) { Write-Dora '[dora] REFUSED: the backend is not up with the Lifestone mod ready; the lead starts it (this script never does)'; exit 1 }
Write-Dora "[dora] start tag=$Tag level=$Level build=$(if ($copy) { "$finalName from the file of $($copy['source']['name'])" } elseif ($Build) { $Build } else { 'default' }) test=$(if ($commands.OrderLine) { $commands.OrderLine } else { 'none' }) hop=$([bool]$Hop) commit=$((& git -C $repoRoot rev-parse HEAD).Trim()) $($buildStamps -join ' ')"
foreach ($note in $commands.Notes) { Write-Dora "[dora] override: $note" }
if ($copy) {
    foreach ($note in $copyNotes) { Write-Dora "[dora] $note" }
    Set-DoraRunCopy -Path (Join-Path $repoRoot $copyJson)
    Write-Dora "[dora] copy: the character file of $($copy['source']['name']) is $FromFile, run as $copyJson; the character is $finalName on the account $Account; her settings file is $settingsPath"
}

$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'; $env:DOTNET_NOLOGO = '1'; $env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'; $env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'

function Start-DoraProcess([string] $Exe, [string[]] $Arguments, [string] $LogFile) {
    $p = Start-Process -FilePath $Exe -ArgumentList (Format-DoraLine $Arguments) -WorkingDirectory $repoRoot -NoNewWindow -PassThru -RedirectStandardOutput $LogFile -RedirectStandardError "$LogFile.err"
    try { $p.PriorityClass = 'BelowNormal' } catch { }
    return $p
}

if (-not $SkipBuild) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $buildLog = Join-Path $outDir 'build-console.txt'
    $p = Start-DoraProcess 'dotnet' $commands.Build $buildLog
    while (-not $p.WaitForExit(15000)) {
        if ($clock.Elapsed.TotalSeconds -ge $BuildTimeoutSeconds) { try { $p.Kill($true) } catch { }; Write-Dora "[dora] FAIL build: no end within $BuildTimeoutSeconds s (the build's limit, -BuildTimeoutSeconds); see $buildLog"; exit 1 }
    }
    $p.WaitForExit()
    # The host logs to the error stream: the verdict line is in "$buildLog.err" (live 2026-12-01, foundry-89-b: "INFO  dora: verdict how=...").
    $verdict = @(Get-Content -LiteralPath $buildLog, "$buildLog.err" -ErrorAction SilentlyContinue | Where-Object { $_ -match 'dora: verdict |dora: dora build: ' }) | Select-Object -Last 3
    foreach ($line in $verdict) { Write-Dora "[dora] build: $line" }
    if ($p.ExitCode -ne 0) { Write-Dora "[dora] FAIL build: exit code $($p.ExitCode) after $([int]$clock.Elapsed.TotalSeconds) s; see $buildLog"; exit 1 }
    # Her bind as saved: one read-only SELECT of her lifestone rows after the build's log off, asked again while ACE's save is not in (at most $BindSavedSeconds s).
    $verdictLine = [string](@($verdict | Where-Object { $_ -match 'dora: verdict ' }) | Select-Object -Last 1)
    $bindSql = "SELECT p.position_Type, HEX(p.obj_Cell_Id) FROM ``character`` c JOIN biota_properties_position p ON p.object_Id = c.id WHERE c.name = '$($finalName -replace "'", "''")' AND c.is_Deleted = 0 AND c.delete_Time = 0 AND p.position_Type IN (4, 15)"
    $bindClock = [Diagnostics.Stopwatch]::StartNew()
    do {
        $read = Invoke-LsSql -Cfg $cfg -Cnf $cfg.AceCnf -Database 'ace_shard' -Sql $bindSql -AllowFailure -TimeoutSec 30
        $bindRows = @("$($read.StdOut)" -split "`r?`n" | Where-Object { $_.Trim() })
        $bindWhy = if ($read.ExitCode -ne 0) { "bind: the shard could not be read (exit code $($read.ExitCode))" } else { Get-DoraBindVerdict -Verdict $verdictLine -Rows $bindRows -Hop:$Hop }
        if (-not $bindWhy -or $bindClock.Elapsed.TotalSeconds -ge $BindSavedSeconds) { break }
        Start-Sleep -Seconds 2
    } while ($true)
    if ($bindWhy) { Write-Dora "[dora] FAIL build: $bindWhy (saved rows: $($bindRows -join '; '); asked for $([int]$bindClock.Elapsed.TotalSeconds) s)"; exit 1 }
    Write-Dora "[dora] build: her bind is saved in the shard ($($bindRows -join '; '))"
    if ($copy) {
        # Check after: the new character as the shard saved it against the file, every item and every row (the build's Done step compared her sheet and what she carries by weenie).
        try { $her = Read-CharacterSheet -Name $finalName -Invoke $readShard } catch { Write-Dora "[dora] FAIL build: copy: $($_.Exception.Message)"; exit 1 }
        $copyDiffs = @(Compare-CharacterFileItems -Source @($copy['items']) -Her @($her.items) -SourceGuid ([uint32]$copy['source']['guid']) -HerGuid ([uint32]$her.guid)) + @(Compare-CharacterFileAugmentations -Source $copy['sheet']['augmentations'] -Her $her.augmentations)
        foreach ($d in $copyDiffs) { Write-Dora "[dora] copy: differs: $d" }
        if ($copyDiffs.Count -gt 0) { Write-Dora "[dora] FAIL build: copy: the saved $finalName is not the file of $($copy['source']['name']): $($copyDiffs.Count) difference(s)"; exit 1 }
        Write-Dora "[dora] copy: her $(@($her.items).Count) saved items (worn, main pack, side packs) are the file's $(@($copy['items']).Count), row by row (not compared: $((Get-CharacterFileRowsNotCompared).Keys -join ', '), and an instance id that names the source's character, which names hers); augmentations $(if (@($her.augmentations.Keys).Count) { (@($her.augmentations.Keys) | ForEach-Object { "$_ = $($her.augmentations[$_])" }) -join ', ' } else { 'none' })"
    }
    Write-Dora "[dora] build: ok in $([int]$clock.Elapsed.TotalSeconds) s; her sheets are in cache\dora\sheet"
    $sheets = Join-Path $repoRoot 'cache/dora/sheet'
    if (Test-Path -LiteralPath $sheets) { Copy-Item -LiteralPath $sheets -Destination (Join-Path $outDir 'sheet') -Recurse }
}

if ($tests.Count -eq 0) { Write-Dora '[dora] done: built, no test asked'; exit 0 }

# Her own desk folder: a stop file or a picture left by her last run would end this one at once or pass for a live one.
$desk = Join-Path $repoRoot 'cache/avatar/dora'
$stopFile = Join-Path $desk 'stop'
$statusFile = Join-Path $desk 'status.json'
foreach ($stale in @($stopFile, $statusFile)) { if (Test-Path -LiteralPath $stale) { Remove-Item -LiteralPath $stale -Force; Write-Dora "[dora] removed her last run's $(Split-Path -Leaf $stale)" } }

if ($Graphics) {
    # Check, act, check: her settings file is read, the graphics level's keys set, and read back.
    $prefsPath = Get-DoraPreferencesPath -RepoRoot $repoRoot
    $prefsText = if (Test-Path -LiteralPath $prefsPath) { Get-Content -LiteralPath $prefsPath -Raw } else { '' }
    $wanted = Get-DoraGraphics -Level $Graphics
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $prefsPath) | Out-Null
    Set-Content -LiteralPath $prefsPath -Value (Set-DoraPreferences -Text $prefsText -Section 'Render' -Values $wanted) -NoNewline -Encoding utf8NoBOM
    $readBack = Get-Content -LiteralPath $prefsPath -Raw
    $missing = @($wanted.Keys | Where-Object { $readBack -notmatch "(?m)^$_=$([regex]::Escape($wanted[$_]))\r?$" })
    if ($missing.Count -gt 0) { Stop-Dora "graphics ${Graphics}: $prefsPath does not read back $($missing -join ', ')" }
    Write-Dora "[dora] graphics ${Graphics}: $(($wanted.Keys | ForEach-Object { "$_=$($wanted[$_])" }) -join ' ') in $prefsPath"
}

$gameClock = [Diagnostics.Stopwatch]::StartNew()
$game = Start-DoraProcess $pwshExe $commands.Game (Join-Path $outDir 'game-console.txt')
$orderProcess = $null
$orderGiven = $false
$ownSince = $null
$serveSince = $null
$stopped = ''
$recording = $null
$recordTried = $false
$inWorldSeconds = 300   # the login, the world's load and her start checks: past it with no live picture the order is not given and the run is stopped by name
while (-not $game.WaitForExit(2000)) {
    $now = [datetime]::UtcNow
    $dora = Get-DoraStatus $statusFile
    $live = (Test-DoraStatusLive $dora $now) -and ((Get-DoraField $dora 'character.name') -eq 'Dora')
    if (-not $stopped) {
        $why = ''
        if (-not $orderGiven -and -not $live -and $gameClock.Elapsed.TotalSeconds -gt $inWorldSeconds) { $why = "no live picture of Dora in the world within $inWorldSeconds s: the order was not given" }
        if (-not $why -and -not $ServeMinutes -and $orderGiven -and $orderProcess -and $orderProcess.HasExited) { $why = "the test's order ended (order-console.txt)" }
        if (-not $why -and $serveSince -and ($now - $serveSince).TotalMinutes -ge $ServeMinutes) { $why = "her serve window of $ServeMinutes minutes is over" }
        if (-not $why -and $ownSince -and ($now - $ownSince).TotalMinutes -ge $OwnMinutes) { $why = "her own play's $OwnMinutes minutes are over" }
        if ($why) {
            $stopped = $why
            New-Item -ItemType Directory -Force -Path $desk | Out-Null
            Set-Content -LiteralPath $stopFile -Value $why -Encoding utf8
            Write-Dora "[dora] stop: $why; the stop file is written and she goes home at her next safe point"
        }
    }
    if ($Record -and -not $recordTried -and -not $stopped -and $live) {
        $recordTried = $true
        $window = Find-LifestoneGameWindow -CommandLineLike '--autopilot-climber=Dora' -StableSeconds 3 -TimeoutSeconds $recordWindowSeconds
        if ($window) {
            $recording = Start-WindowRecording -FfmpegPath $ffmpegCheck.Path -Window $window -LimitSeconds $TimeoutSeconds -SegmentSeconds $recordSegmentSeconds -Folder $recordFolder -Label 'dora'
            Write-Dora "[dora] record: started on her window $($window.Width)x$($window.Height) (hwnd $($window.Hwnd), pid $($window.Pid)) $([int]$gameClock.Elapsed.TotalSeconds) s after the game's start"
        }
        else {
            $stopped = "-Record: no game window of hers within $recordWindowSeconds s of her first live picture"
            New-Item -ItemType Directory -Force -Path $desk | Out-Null
            Set-Content -LiteralPath $stopFile -Value $stopped -Encoding utf8
            Write-Dora "[dora] stop: $stopped; the stop file is written"
        }
    }
    if (-not $orderGiven -and -not $stopped -and $live -and $ServeMinutes) {
        $orderGiven = $true
        $serveSince = $now
        Write-Dora "[dora] serve: no order is given; she takes the MCP's orders for $ServeMinutes minutes (from $([int]$gameClock.Elapsed.TotalSeconds) s after the game's start)"
    }
    if (-not $orderGiven -and -not $stopped -and $live -and $OwnMinutes) {
        $orderGiven = $true
        $ownSince = $now
        Write-Dora "[dora] own play: no order is given; she plays her own ladder for $OwnMinutes minutes (from $([int]$gameClock.Elapsed.TotalSeconds) s after the game's start)"
    }
    if (-not $orderGiven -and -not $stopped -and $live) {
        $orderGiven = $true
        $orderArgs = @('-NoProfile', '-File', 'tools/order.ps1', '-Run', 'dora', '-WaitSeconds', "$TimeoutSeconds", '-ExpiresSeconds', "$([Math]::Min($TimeoutSeconds, 86400))") + @($commands.OrderLine -split ' ')
        $orderProcess = Start-DoraProcess $pwshExe $orderArgs (Join-Path $outDir 'order-console.txt')
        Write-Dora "[dora] order: $($commands.OrderLine) (given $([int]$gameClock.Elapsed.TotalSeconds) s after the game's start)"
    }
}
$game.WaitForExit()
if ($orderProcess -and -not $orderProcess.HasExited) { try { $orderProcess.Kill($true) } catch { } }
$video = ''
if ($Record) {
    Stop-WindowRecording -Recording $recording -Label 'dora'
    $segments = @(Get-ChildItem -LiteralPath $recordFolder -File -Filter 'rec-*.ts' -ErrorAction SilentlyContinue | Sort-Object Name)
    if ($segments.Count -gt 0) {
        # The segments joined without re-encoding: ffmpeg's concat demuxer reads the list beside them.
        $list = Join-Path $recordFolder 'concat.txt'
        Set-Content -LiteralPath $list -Value (($segments | ForEach-Object { "file '$($_.Name)'" }) -join "`n") -Encoding ascii
        $videoPath = Join-Path $outDir 'video.mp4'
        & $ffmpegCheck.Path -hide_banner -loglevel error -y -f concat -safe 0 -i $list -c copy -movflags +faststart $videoPath 2>&1 | ForEach-Object { Write-Dora "[dora] record: ffmpeg: $_" }
        if ($LASTEXITCODE -eq 0 -and (Test-Path -LiteralPath $videoPath)) { $video = $videoPath }
    }
    Write-Dora "[dora] record: $(if ($video) { "$video, $([Math]::Round((Get-Item -LiteralPath $video).Length / 1MB, 1)) MB from $($segments.Count) segment(s)" } else { "FAIL: no video ($($segments.Count) segment(s) in $recordFolder)" })"
}

# Everything of the run into its folder: her desk's picture, events and sheets, and the game's own logs.
foreach ($name in @('status.json', 'events.ndjson', 'sheets', 'outbox')) {
    $from = Join-Path $desk $name
    if (Test-Path -LiteralPath $from) { Copy-Item -LiteralPath $from -Destination (Join-Path $outDir "desk-$name") -Recurse }
}
# Her game's logs sit beside her preferences, in her slot's user data, wherever the system keeps it (Get-DoraPreferencesPath).
$gameLogs = Join-Path (Split-Path -Parent (Get-DoraPreferencesPath -RepoRoot $repoRoot)) 'logs'
if (Test-Path -LiteralPath $gameLogs) { Copy-Item -LiteralPath $gameLogs -Destination (Join-Path $outDir 'game-logs') -Recurse }
Write-Dora "[dora] done: the game exited with code $($game.ExitCode) after $([int]$gameClock.Elapsed.TotalSeconds) s; order_given=$orderGiven stop=$(if ($stopped) { $stopped } else { 'none' })"
exit $(if ($game.ExitCode -eq 0 -and $orderGiven -and (-not $Record -or $video)) { 0 } else { 1 })

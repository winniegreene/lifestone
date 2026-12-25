<#
.SYNOPSIS
    The lead's driver for the level ladder's climb (M6 item 0 F5, review 0-R3): the climber's creation, the climber journey and the level up job, in order, with one summed verdict.

.DESCRIPTION
    The climb is three processes, and each judges only its own mod verbs. This script runs them in order against the lead's running backend and sums them:
      step 1  headless --scenario=climber-create --fresh-character on the climber's account: the climber is deleted and re-created from its template (the new copy purges the old, M4 D44/D45).
              A climber whose row says it is kept (Hazzard) is only made: a start is refused while he lives, and -Recreate or -Resume says what else is wanted.
      step 2  headless --scenario=journey with the climber's first journey: the Academy and the Pathwarden by play, cheat-free.
      step 3  the play host's level up job for the climber (tools\play.ps1 -Offscreen -IsolateUserData -KeepServer ... --autopilot-job=level-up).
    Step 3 is refused unless step 1 read granted=0 and step 2 read cheat_free=yes granted=0 place=0 recovery_place=0 in THIS run (a count a log did not give is a refusal, not a zero).
    With -OneWindow (M6 onscreen start) the three run as ONE play process in one window (--login-check=climber-start): the creation through the retail screens, the journey and the level up job, the same rule enforced in the game
    and read again here from the one log.
    It ends with ONE line, report-only (D27):
      [climb] verdict level_start= level_end= rung= kills= deaths= granted= place= recovery_place= minutes= (then casters= and health_by_level=<level>:<health>,... when the log gives them)
    The backend is the lead's: this script never starts or stops it, never runs server\*.ps1, and refuses unless the backend is up with the Lifestone mod ready. It holds the display on during step 3
    the way the gate does (tools\lib\GateHost.psm1: one child process holding SetThreadExecutionState, ended in the finally; no setting is changed). A run touches the climber's own account and character only.
    One run at a time plays on an account: a start beside a run this script began there is refused by name before anything signs in, since the sign-in alone would throw that run off the server.

.PARAMETER Climber
    Who climbs: Winnie (the default), Qwinnie or Hazzard. The table in tools\lib\Climb.psm1 has a row for each: the account, the first journey, the desk, whether the settings file decides the run's switches, and whether a start keeps a living character.

.PARAMETER Minutes
    The level up job's duration stop rule in minutes (--autopilot-minutes). Default 0: no time rule, so the run ends at
    -TargetLevel or a stop (the owner, 2026-11-23: a sprint has no time cap). The game keeps a timeout all the same
    (CLAUDE.md, "Running Godot"): with no time rule it is a week, the option's 10080 minutes, plus the walk home.

.PARAMETER TargetLevel
    The level up job's level stop rule (--autopilot-level). Default 10.

.PARAMETER SkipCreate
    Resume from the existing climber: steps 1 and 2 are skipped, with a WARN that their counts are not in the sum, and her settings file is kept. Without it she is re-created, and a settings file of hers that
    is not her template's is renamed aside (Autopilot-<climber>.ini.before-<UTC time>) and the template copied in its place. A climber that a start keeps (Hazzard) keeps his file too, unless -Recreate is given.

.PARAMETER ClearVillaChests
    On a paired Qwinnie -SkipCreate resume, archive both villa chests and verify they are empty before either client starts.
    A pending one-time request runs automatically. See docs/villa-resume.md for failure handling and backup locations.
.PARAMETER SoloResume
    Resume an existing Qwinnie from before Wren pairing. Requires -SkipCreate and refuses a paired run.

.PARAMETER Recreate
    Only for a climber that a start keeps (Hazzard): deletes the living character and makes a new one (--climber-recreate), with the settings file from the template as in any re-creation. Without it the game refuses a start while he
    lives, before anything is deleted or made. The old copy stays on the account, pending deletion, until the server drops it (docs\hazzard.md, "Starting him"). Not with -SkipCreate or -Resume.

.PARAMETER Resume
    With -OneWindow, only for a climber that a start keeps (Hazzard): goes on with a run that ended between his creation and the end of his first journey (--climber-resume). He is entered as he stands and checked as a new one is, the
    parts of the journey that are done are passed over by name and the rest is played, then the same gate and the level up job. A state it cannot go on from is refused by name (docs\hazzard.md, "Starting him"). Not with -SkipCreate or
    -Recreate.

.PARAMETER OutDir
    Where the step logs and the verdict go. Default cache\m6\climb\<UTC time>.

.PARAMETER NoBuild
    Skip the one `dotnet build` before step 1 (a build that was just made). The builds in place must then be this checkout's: the headless host of steps 1 and 2 and the game of step 3 are checked
    against the working tree, and a stale one is refused by name (stale-build; docs/development.md, "The build stamp").

.PARAMETER AllowStaleBuild
    Run the builds in place even when they were not built from this checkout (an older build run on purpose). The log still names each build's stamp as stale.

.PARAMETER HeadlessTimeoutSeconds
    Hard stop of each headless step (default 2400).

.PARAMETER NoDisplayHold
    Skip the display hold of step 3.

.PARAMETER NoLoot
    Leave the level up job's looting off (--fight-loot is on by default here: M6 item 2, the gear floor and the equip pass run on the loot trips, and a climber that never loots never buys its second caster or wears a better piece).

.PARAMETER NoQuests
    The sprint (M6 item 14): passes --autopilot-ladder-quests=off to the level up job: no quest errand from home, no trophy turn-in and no trophy want. Steps 1 and 2 are unchanged (the Academy and the Pathwarden chest are her first gear).

.PARAMETER Quests
    A quest selection (M6 14 guard task, off by default): passes --autopilot-ladder-quests=<list> to the level up job, which then runs only the quests the list names, by the quest catalog's keys or the group 'tusks' (every tusk
    turn-in), the rest off; a kill task it names is run (for example 'tusks,tusker-guard-kill-task': the tusk turn-ins and the Tusker Guard Kill Task). The game checks the keys and refuses an unknown one by name. Not with -NoQuests.

.PARAMETER NoBuffBot
    Passes --autopilot-buff-bot=off to the creation and to the level up job: the character is created and trained in the order of before item 14 (Creature Enchantment first) and buffs herself alone. Default: the bot is used, and its
    skill order (Life Magic, Item Enchantment, Mana Conversion, Creature Enchantment) is the creation's and the job's.

.PARAMETER TrialGround
    The trial switch (M6 item 14, off by default): passes --autopilot-trial-ground=<key> and --autopilot-trial-minutes to the level up job, which hunts that later rung's ground (for example tusker-quarters at level 49)
    in place of the ladder's own rung for -TrialMinutes of fight time from her first kill there, then returns to the ladder's rung by a normal rung change. The game reads the trial's rules (a later rung's ground or alternate,
    the entry portal's level range, the gate) and refuses it by name ('ladder: trial: refused: ...'), and the ladder goes on as usual. Not with -DenRun or -DenRunRehearse. Use it with -SkipCreate.

.PARAMETER TrialMinutes
    The trial's minutes of fight time (1 to 1440, default 30). Read only with -TrialGround.

.PARAMETER StartQuest
    A quest started at once (M6 14, the owner's ruling, 2026-11-16: start the quest on request (a way to trigger the autopilot to start the quest at once); off by default): passes --autopilot-start-quest=<key> to the level up job, which runs that quest's
    errand from home at the run's start (after its first audit, trip and buff pass), then goes on with the ladder; when the errand ends, done, failed or cut, the ladder resumes and the errand's retry rules apply. The game checks the
    key against the quest catalog and the quest's level gate and refuses by name. Not with -DenRun or -DenRunRehearse. Use it with -SkipCreate (for example -StartQuest atlan-wand).
    The run's quest selection (-NoQuests, -Quests) does not hold the start quest back: it is asked by name. An on-demand quest is started only this way or by an order,
    never by -Quests. Lady Aerfalle needs her quest places and the land graph: -StartQuest lady-aerfalle-easy -GroundsDir cache\auto-ground\places
    -LandGraph cache\world-walk\lady-graph\world-routes.bin (docs\session.md section 218).

.PARAMETER HoldGrounds
    Grounds held for the session (M6 14; default none): passes --autopilot-hold-grounds=<key,key> to the level up job, whose every way out then holds each by name (a crossing given up) and hunts the rung's other ground or the
    rung before it. For a ground found unsafe live until its cause is fixed (the Tusker Armory after the death of 2026-11-14). Since M6 barracks and armory (the owner's decision, 2026-11-21) the Tusker
    Armory is the rung from level 50: holding tusker-armory keeps her on the Barracks from 50 on; tusker-holding is the Armory's alternate (docs\session.md section 125).

.PARAMETER Settings
    Which of the climber's settings files the level up job reads (--settings=<name>: Autopilot-<name>.ini in her user data; default her own, Autopilot-<climber>.ini). A file of that name must be there already, and its plays_as must be
    the climber's own.

.PARAMETER Resolution
    The game window's size, WxH: overrides the settings file's pc_window or mac_window, logged. Not with -FullScreen.

.PARAMETER FullScreen
    The game window fills the screen at its own resolution: overrides the settings file's window, logged.

.PARAMETER UiScale
    The retail UI's whole-number scale, 1 to 16 (--ui-scale): overrides the settings file's pc_ui_scale or mac_ui_scale, logged.

.PARAMETER System
    Which system's [Display] values are read, pc or mac (default: the machine's own; for the tests).

.PARAMETER NoVilla
    Passes --autopilot-villa=off to the level up job (M6 villa, default on): no writ stones, lockpick, purchase, storage or rent steps at the town trips. For a character
    about to be rebuilt (the owner, 2026-11-16: the rebuild tosses everything), whose villa steps would only spend her hunting time.

.PARAMETER GroundsDir
    Supplies a directory of proved grounds. Without an override the launcher prepares allowed generated
    dungeons from the character's [Grounds] list. The game scores eligible grounds on the live sheet.
    Use 'ready' to refresh the gathered folder explicitly (tools/grounds-ready.ps1).

.PARAMETER Finish
    The end goals the level stop waits for (default none): passes --autopilot-finish=<list> to the level up job. The list names the Atlan weapon the climber's ladder makes
    (wand, or sword for a climber that plays as a fighter; the other's word is refused by name), villa (the purchase of her house) and turn-ins (a held trophy
    that is due, a kill task whose kills are complete), or all. While a named goal is open, -TargetLevel does not stop the run: the weapon and the villa stay open until they are done (a failure only sets a step aside for
    one buff cycle), and only a goal the stop level puts out of reach is closed, with a warning at the run's start. A held trophy alone holds nothing: the stop's way home hands it in. A stop request and -Minutes stop the run as always (docs\session.md section 213). Not with -DenRun or -DenRunRehearse.

.PARAMETER LandGraph
    The land graph (off by default; the lead turns it on): passes --autopilot-land-graph=<file> to the level up job, whose walks then follow the land's own way round water and ridges past the
    attached tiles (docs\wayfinding.md, "The land graph"). The file is the world walk's world-routes.bin, a path relative to the repository with no space. A missing file is refused here; one of
    another tile version stops the game's start by name. A generated ground or quest place proved with -LandGraph on tools\auto-ground.ps1 is refused by a run without it.

.PARAMETER DenRun
    The den run's order (M6 item 14, off by default): passes --autopilot-den-run to the level up job, which then does one thing and stops: the trip home with its sale, the buff bot (the word all), her own pass, one run to the Black
    Spawn Den's entrance that never stops to fight, a minute inside, the tie at the entrance and home. It stops den-run:tied (exit code 0) or by the failure's name (exit code 1), and refuses to start under level 40. Use it with
    -SkipCreate on the character that reached level 40. The level stop rule (-TargetLevel) is not read while the order stands.

.PARAMETER DenRunRehearse
    The den run's rehearsal (M6 item 14, off by default): passes --autopilot-den-run-rehearse to the level up job: the den run's order with its road cut short: the hops to Danby's Outpost, a run-only run toward the
    Desert March Portal that ends 25 m short of it, Lifestone Recall home, and the stop den-run:rehearsed (exit code 1: no tie was meant) with each leg's metres, seconds, attackers and drinks in the log.

.PARAMETER RequireM6
    Require an unattended one-window Qwinnie run with the Atlan wand and an owned villa at level 80 or above.
.PARAMETER NoOrders
    With -SteerRun (2026-11-17): the run takes no command orders. By default a watched run passes --autopilot-steer-orders, so tools\order.ps1 -Run <run> <line> (trip, rebuff, quest <key>, ladder, home, pause,
    resume, status, help; docs\commands.md) reaches her by the same runner as the chat's /trip, /rebuff, /quest and /ladder. The desk's controls (start, stop_here, ...) stay refused (observe-only) either way.

.PARAMETER Record
    Records the game window to video during step 3 (the hero cut; off by default), the way tools\soak.ps1 -Record does, through tools\WindowCapture.psm1: ffmpeg's gfxcapture source on the game window itself, never a screen
    region (a window on top is not recorded). Needs ffmpeg 8 or later on PATH; without it, or without gfxcapture, the script refuses before anything starts. Adds --video-sync-marker and the hero cut's screen to step 3's game arguments: --clean-hud (no diagnostic text), --video-chat (the main chat 0.37 of the window tall, 400 at 1080, and as wide as it can be short of her), --video-timer=<TargetLevel> (the clock since her creation, under the indicators, stopping at the target level) and --video-cantrip-look (each ideal great cantrip she loots looked at in the examine window with the paper doll and packs up, 3 s). The game plays at 1920x1080, as a -SteerRun run does. The window is
    this run's Godot window (its command line holds --video-sync-marker), found after step 3 starts; if none appears within 180 s the run goes on unrecorded. Files: rec-NNN.ts (MPEG-TS: a crash loses nothing already
    written), segments.csv, record.txt and ffmpeg.log in -RecordDir. Steps 1 and 2 are headless and are not recorded. -PlanOnly prints the recording plan (no window exists then, so the window handle is a placeholder).

.PARAMETER RecordDir
    Where the recording's files go (a launch argument only; nothing is written to a tracked file). Default <OutDir>\record. Read only with -Record.

.PARAMETER RecordSegmentSeconds
    The length of one recording file in seconds (default 3600, soak.ps1's). Read only with -Record.

.PARAMETER TimerLevel
    The level the on-screen clock (--video-timer) stops at, never above -TargetLevel.
    Defaults to 80 with -RequireM6 and 126 otherwise. Read only with -Record.

.PARAMETER OneWindow
    M6 onscreen start (owner ruling 2026-11-19: the sprint's whole run in one game window, one process, recorded from its first frame): the three steps run as ONE tools\play.ps1 process with --login-check=climber-start. In the window the live
    climber is deleted on the character screen and the new one made through character creation's pages to the same template the headless creation sends (checked, the old copy purged: the same '[climber] verdict' line); the start-up
    journey (the Academy and the Pathwarden quest) runs in the same session ('journey done', 'journey climber' lines); the game's own gate ('climber start: gate level_up=allowed|refused', the same rule as step 3's) then lets the level up job
    start in the same window with the level up arguments this script builds (every switch above applies). The verdict and gate lines below are read from the one log; the script applies its own rule to them too and reports a
    disagreement with the game's as a finding. With -Record the window is recorded from the character screen on: the game holds at the character list until the recording has begun (--climber-start-wait-file). The one process's hard
    stop is the level up job's plus -HeadlessTimeoutSeconds. Not with -SkipCreate. Off by default: the three-step path is unchanged.

.PARAMETER CreationPace
    With -OneWindow: --video-pace, the seconds each character-creation page and each step of the old climber's delete is held (and a quarter of it after each attribute and skill change), so a viewer can follow the delete and the creation (0 to 10; default 1.8, the M2 hero video's pace,
    docs/session.md). Read only with -OneWindow.

.PARAMETER GameOption
    Other game options, each --<name>=<value>, appended to the level up job's game arguments in the order given, for a rule with no switch here (for example --walk-group=report). Refused by name before
    anything starts (tools\lib\GameOption.psm1, the check tools\dora.ps1 uses): a malformed entry, a space in a value, an option this launcher sets (its switch is named where it has one), the same
    option twice, and an option the game does not register. From pwsh -File a list may be one word joined by commas.

.PARAMETER PlanOnly
    Prints the three command lines (with -OneWindow, the one) and the rules and exits 0. Starts nothing, reads no backend state.

.EXAMPLE
    pwsh -File tools\climb.ps1 -PlanOnly
.EXAMPLE
    pwsh -File tools\climb.ps1 -Minutes 120 -TargetLevel 10
.EXAMPLE
    pwsh -File tools\climb.ps1 -Climber Qwinnie -GameOption '--walk-group=report'
.EXAMPLE
    pwsh -File tools\climb.ps1 -Climber Hazzard -OneWindow -TargetLevel 5
#>
[CmdletBinding()]
param(
    [ValidateRange(0, 10080)]
    [int] $Minutes = 0,
    [ValidateRange(1, 275)]
    [int] $TargetLevel = 10,
    [switch] $SkipCreate,
    [switch] $ClearVillaChests,
    [switch] $SoloResume,
    [switch] $Recreate,
    [switch] $Resume,
    [string] $OutDir = '',
    [switch] $NoBuild,
    [switch] $AllowStaleBuild,
    [int] $HeadlessTimeoutSeconds = 2400,
    [switch] $NoDisplayHold,
    [switch] $NoLoot,
    [switch] $NoQuests,
    [string] $Quests = '',
    [switch] $NoBuffBot,
    [string] $TrialGround = '',
    [ValidateRange(1, 1440)]
    [int] $TrialMinutes = 30,
    [string] $HoldGrounds = '',
    [string] $StartQuest = '',
    [switch] $NoVilla,
    [string] $GroundsDir = '',
    [ValidatePattern('^(none|all|(wand|sword|villa|turn-ins)(,(wand|sword|villa|turn-ins))*)$')]
    [string] $Finish = 'none',
    [string] $LandGraph = '',
    [switch] $DenRun,
    [switch] $DenRunRehearse,
    [switch] $PlanOnly,
    [switch] $Record,
    [string] $RecordDir = '',
    [ValidateRange(10, 86400)]
    [int] $RecordSegmentSeconds = 3600,
    [ValidateRange(2, 275)]
    [int] $TimerLevel = 126,
    [string] $Climber = 'Winnie',
    [string] $SteerRun = '',
    [switch] $NoOrders,
    [switch] $RequireM6,
    [switch] $OneWindow,
    [ValidateRange(0.0, 10.0)]
    [double] $CreationPace = 1.8,
    [ValidatePattern('^([A-Za-z0-9][A-Za-z0-9_-]{0,63})?$')]
    [string] $Settings = '',
    [ValidatePattern('^(\d+x\d+)?$')]
    [string] $Resolution = '',
    [switch] $FullScreen,
    [ValidateRange(0, 16)]
    [int] $UiScale = 0,
    [ValidateSet('', 'pc', 'mac')]
    [string] $System = '',
    [string[]] $GameOption = @()
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$pwshExe = (Get-Process -Id $PID).Path
Import-Module (Join-Path $PSScriptRoot 'lib/Climb.psm1') -Force -DisableNameChecking
Import-Module (Join-Path $PSScriptRoot 'lib/AutopilotSettings.psm1') -Force -DisableNameChecking
Import-Module (Join-Path $PSScriptRoot 'lib/GameOption.psm1') -Force -DisableNameChecking
try { $who = Get-ClimbClimber -Name $Climber } catch { Write-Host "[climb] REFUSED: -Climber $($_.Exception.Message)"; exit 1 }
$Climber = $who.Name # as the row spells it, whatever case was typed: the level up job plays only the exact name (AutopilotHostLogic.StartRefusal)
$startRefusal = Get-ClimbStartRefusal -Who $who -SkipCreate:$SkipCreate -Recreate:$Recreate -Resume:$Resume -OneWindow:$OneWindow
if ($startRefusal) { Write-Host "[climb] REFUSED: $startRefusal"; exit 1 }
$fresh = Test-ClimbFresh -Who $who -SkipCreate:$SkipCreate -Recreate:$Recreate
if ($RequireM6 -and (-not $OneWindow -or -not $NoOrders -or $Climber -ne 'Qwinnie' -or $TargetLevel -lt 80 -or $Finish -ne 'wand,villa')) {
    throw 'M6 requires -OneWindow -NoOrders -Climber Qwinnie -TargetLevel 80 (or higher) -Finish wand,villa'
}
if ($SoloResume -and (!$SkipCreate -or -not $who.Wren -or $OneWindow)) {
    throw '-SoloResume requires -Climber Qwinnie -SkipCreate and the existing character.'
}
if ($ClearVillaChests -and (!$SkipCreate -or -not $who.Wren -or $SoloResume -or $OneWindow)) {
    throw '-ClearVillaChests requires a paired -Climber Qwinnie -SkipCreate resume.'
}
if ($SkipCreate -and $who.Wren -and !$SoloResume) {
    Import-Module (Join-Path $PSScriptRoot 'lib/VillaResume.psm1') -Force
    $villaStore = Get-VillaResumeStore $repoRoot
}
if ($who.Desk -and -not $SteerRun) {
    # Publish the gear and career sheets on both creation and resume.
    $SteerRun = $who.Desk
    if (-not $who.DeskOrders) { $NoOrders = $true }
}
if ($RequireM6 -and -not $PSBoundParameters.ContainsKey('TimerLevel')) { $TimerLevel = 80 }
$timeoutMinutes = if ($Minutes -gt 0) { $Minutes } else { 10080 }   # no time rule: the game's timeout is --autopilot-minutes' maximum, a week
$playTimeout = $timeoutMinutes * 60 + 900   # the stop rule fires at a safe point; the rest is the walk home and the log off
$minutesText = if ($Minutes -gt 0) { "$Minutes" } else { 'none' }
if ($Quests -and $NoQuests) { Write-Host '[climb] REFUSED: -Quests is a selection and -NoQuests the sprint: give one of them'; exit 1 }
# Where the settings file decides, an option here would override its [Quests] for the run.
if ($who.FileDecides -and ($NoQuests -or $Quests)) { Write-Host "[climb] REFUSED: $($who.Name)'s quests are $($who.Whose) settings file's [Quests]: drop -NoQuests and -Quests (set a quest's line with the MCP's set_setting, or edit Autopilot-$($who.Name).ini)"; exit 1 }
foreach ($questKey in @($Quests -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ })) {
    # An on-demand quest (its file trains a skill for the order, needs_skill) is never the ladder's: the selection cannot run it, so naming it there is refused (docs/autopilot-rules.md, 'Lady Aerfalle on demand').
    $questFile = Join-Path $repoRoot "src\Lifestone.Client\Session\Quests\quests\$questKey.json"
    if ((Test-Path $questFile) -and (Get-Content $questFile -Raw | ConvertFrom-Json).PSObject.Properties['needs_skill']) { Write-Host "[climb] REFUSED: -Quests names $questKey, an on-demand quest the ladder never runs: start it with -StartQuest $questKey (or order it)"; exit 1 }
}
if (-not $Record -and ($RecordDir -or $PSBoundParameters.ContainsKey('RecordSegmentSeconds'))) { Write-Host '[climb] REFUSED: -RecordDir and -RecordSegmentSeconds are read only with -Record'; exit 1 }
if ($OneWindow -and $SkipCreate) { Write-Host '[climb] REFUSED: -OneWindow is the whole run from the climber''s re-creation; -SkipCreate resumes an existing climber: give one of them'; exit 1 }
if (-not $OneWindow -and $PSBoundParameters.ContainsKey('CreationPace')) { Write-Host '[climb] REFUSED: -CreationPace is read only with -OneWindow'; exit 1 }
$oneWindowTimeout = $playTimeout + $HeadlessTimeoutSeconds   # -OneWindow: the creation and the start-up journey run before the level up job in the same process
$settingsTemplate = Join-Path (Join-Path $PSScriptRoot 'templates') "Autopilot-$Climber.ini"
if ($Resolution -and $FullScreen) { Write-Host '[climb] REFUSED: -FullScreen draws at the screen''s own size: give it or -Resolution, not both'; exit 1 }
# The climber's settings file (docs/session.md section 220), or the one -Settings names, decides the run's switches and its window where the climber's row says so; a file not written yet is read from the template that will be copied.
# Winnie's file is her template's first file (a climber's, copied before the run), so her switches stay the launcher's (the game logs that they override her file).
$settingsFile = $null
$settingsFromTemplate = $false
if ($who.FileDecides -or $Settings) {
    $settingsName = if ($Settings) { $Settings } else { $Climber }
    $settingsPath = Join-Path (Get-ClimbUserDataFolder -RepoRoot $repoRoot) "Autopilot-$settingsName.ini"
    # A fresh run re-creates her, and her file is the template's from then on (Set-ClimbSettingsFile -Fresh), so the template decides; any other run plays by the file she has.
    if ((Test-Path -LiteralPath $settingsPath) -and (-not $fresh -or $Settings -or -not (Test-Path -LiteralPath $settingsTemplate))) { $settingsFile = Read-AutopilotSettingsFile -Path $settingsPath }
    elseif (-not $Settings -and (Test-Path -LiteralPath $settingsTemplate)) { $settingsFile = Read-AutopilotSettingsFile -Path $settingsTemplate; $settingsFile.Path = $settingsPath; $settingsFromTemplate = $true }
    elseif ($Settings) { Write-Host "[climb] REFUSED: -Settings $Settings`: no file $settingsPath (the game would write a first file in its place)"; exit 1 }
}
$roleRefusal = Get-ClimbRoleRefusal -Who $who -File $settingsFile
if ($roleRefusal) { Write-Host "[climb] REFUSED: $roleRefusal"; exit 1 }
$finishRefusal = Get-ClimbFinishRefusal -Who $who -Finish $Finish -File $settingsFile
if ($finishRefusal) { Write-Host "[climb] REFUSED: $finishRefusal"; exit 1 }
$systemWord = if ($System) { $System } else { Get-AutopilotSettingsSystem }
$given = @(foreach ($name in 'TargetLevel', 'Minutes', 'NoLoot', 'NoBuffBot') { if ($PSBoundParameters.ContainsKey($name)) { $name } })
# The headless steps (the creation, the journey) have no store for her settings file: they read the one the game plays her by (--settings-file), written from the template before they run (Set-ClimbSettingsFile below), by its repository-relative path.
$playFile = [IO.Path]::GetRelativePath($repoRoot, (Join-Path (Get-ClimbUserDataFolder -RepoRoot $repoRoot) "Autopilot-$(if ($Settings) { $Settings } else { $Climber }).ini")).Replace('\', '/')
$commands = Get-ClimbCommands -Minutes $Minutes -TargetLevel $TargetLevel -PlayTimeoutSeconds $playTimeout -NoLoot:$NoLoot -NoQuests:$NoQuests -Quests $Quests -NoBuffBot:$NoBuffBot -Climber $Climber -SteerRun $SteerRun -NoOrders:$NoOrders -Record:$Record -DenRun:$DenRun -DenRunRehearse:$DenRunRehearse `
    -File $settingsFile -System $systemWord -Given $given -Resolution $Resolution -FullScreen:$FullScreen -UiScale $UiScale -Settings $Settings -AllowStaleBuild:$AllowStaleBuild -SettingsFile $playFile -Recreate:$Recreate
$keptLine = Get-ClimbKeptLine -Who $who -Desk $SteerRun -NoOrders:$NoOrders -SkipCreate:$SkipCreate -Recreate:$Recreate -Resume:$Resume
$fileDecides = { param([string] $Key) Test-AutopilotSettingDecides -File $settingsFile -Key $Key }
if ($settingsFile) { Write-Host "[climb] settings file: $($settingsFile.Path)$(if ($settingsFromTemplate) { ' (from the template, written before the run)' }): its [Settings] and [Display] decide where no switch was given; system $systemWord" }
foreach ($note in $commands.Notes) { Write-Host "[climb] override: $note" }

function ConvertTo-ClimbArgumentString([string[]] $Arguments) {
    # One command-line string: an argument with a space is double-quoted (none holds a quote).
    return ($Arguments | ForEach-Object { if ($_ -match '\s') { '"' + $_ + '"' } else { $_ } }) -join ' '
}

# M6 item 14 (the owner, 2026-11-13): the trial switch joins the level up job's game arguments; its rules are the game's, which refuses a trial by name.
if ($TrialGround) {
    if ($DenRun -or $DenRunRehearse) { Write-Host '[climb] REFUSED: -TrialGround is the level up job''s own loop; the den run is a task of its own (-DenRun, -DenRunRehearse): give one of them'; exit 1 }
    $commands = Add-ClimbTrial -Commands $commands -TrialGround $TrialGround -TrialMinutes $TrialMinutes
}
elseif ($PSBoundParameters.ContainsKey('TrialMinutes')) { Write-Host '[climb] REFUSED: -TrialMinutes is read only with -TrialGround'; exit 1 }
if ($StartQuest) {
    if ($DenRun -or $DenRunRehearse) { Write-Host '[climb] REFUSED: -StartQuest is the level up job''s own loop; the den run is a task of its own'; exit 1 }
    $commands = Add-ClimbStartQuest -Commands $commands -StartQuest $StartQuest
    Write-Host "[climb] start quest: $StartQuest (-StartQuest: the level up job runs its errand from home at the run's start, then the ladder; the game refuses it by name if a rule fails)"
}
if ($HoldGrounds) {
    if ($DenRun -or $DenRunRehearse) { Write-Host '[climb] REFUSED: -HoldGrounds is the level up job''s own loop; the den run is a task of its own'; exit 1 }
    $commands = Add-ClimbHoldGrounds -Commands $commands -HoldGrounds $HoldGrounds
    Write-Host "[climb] hold: grounds=$HoldGrounds (-HoldGrounds: every way out holds them by name for the session)"
}
if ($NoVilla) {
    if ($DenRun -or $DenRunRehearse) { Write-Host '[climb] REFUSED: -NoVilla is the level up job''s own loop; the den run is a task of its own'; exit 1 }
    $levelUp = @($commands.LevelUp)
    $at = -1
    for ($i = 0; $i -lt $levelUp.Count; $i++) { if ($levelUp[$i] -like '-GameArgs:*') { $at = $i } }
    if ($at -lt 0) { Write-Host '[climb] REFUSED: the level up command has no -GameArgs: to add --autopilot-villa=off to'; exit 1 }
    $levelUp[$at] += ' --autopilot-villa=off'
    $commands.LevelUp = $levelUp
    Write-Host '[climb] villa: off (-NoVilla: no villa steps at the town trips)'
}
$discover = @()
if ((-not $GroundsDir -or $GroundsDir -eq 'ready') -and -not $DenRun -and -not $DenRunRehearse) {
    $discover = @(Get-AutopilotGeneratedGround -File $settingsFile)
    if ($discover.Count) { $GroundsDir = 'ready' }
}
$refreshGrounds = $GroundsDir -eq 'ready'
if ($GroundsDir) {
    if ($DenRun -or $DenRunRehearse) { Write-Host '[climb] REFUSED: -GroundsDir is the level up job''s own loop; the den run is a task of its own'; exit 1 }
    if ($refreshGrounds) {
        # The gathered grounds of the main checkout, brought up to date before the run (tools\grounds-ready.ps1).
        $common = (& git -C $repoRoot rev-parse --path-format=absolute --git-common-dir).Trim()
        $groundsFull = [IO.Path]::GetFullPath((Join-Path (Split-Path -Parent $common) "cache\auto-ground\ready\$Climber"))
    }
    else {
        $groundsFull = [IO.Path]::GetFullPath((Join-Path $repoRoot $GroundsDir))
        if ([IO.Path]::IsPathRooted($GroundsDir)) { $groundsFull = [IO.Path]::GetFullPath($GroundsDir) }
        if (-not (Test-Path -LiteralPath $groundsFull -PathType Container)) { Write-Host "[climb] REFUSED: -GroundsDir $groundsFull is not a folder"; exit 1 }
    }
    $levelUp = @($commands.LevelUp)
    $at = -1
    for ($i = 0; $i -lt $levelUp.Count; $i++) { if ($levelUp[$i] -like '-GameArgs:*') { $at = $i } }
    if ($at -lt 0) { Write-Host '[climb] REFUSED: the level up command has no -GameArgs: to add --autopilot-grounds-dir to'; exit 1 }
    $levelUp[$at] += " --autopilot-grounds-dir=$groundsFull"
    $commands.LevelUp = $levelUp
    Write-Host "[climb] grounds: $groundsFull (-GroundsDir: generated grounds a hunt order may name)"
}
if ($Finish -ne 'none') {
    if ($DenRun -or $DenRunRehearse) { Write-Host '[climb] REFUSED: -Finish is the level up job''s own loop; the den run is a task of its own'; exit 1 }
    $finishWords = @($Finish -split ',')
    if (@($finishWords | Sort-Object -Unique).Count -ne $finishWords.Count) { Write-Host "[climb] REFUSED: -Finish $Finish names a goal twice; the game refuses the option"; exit 1 }
    $levelUp = @($commands.LevelUp)
    $at = -1
    for ($i = 0; $i -lt $levelUp.Count; $i++) { if ($levelUp[$i] -like '-GameArgs:*') { $at = $i } }
    if ($at -lt 0) { Write-Host '[climb] REFUSED: the level up command has no -GameArgs: to add --autopilot-finish to'; exit 1 }
    $levelUp[$at] += " --autopilot-finish=$Finish"
    $commands.LevelUp = $levelUp
    Write-Host "[climb] finish: $Finish (-Finish: the level stop waits while a named goal is open and can still move)"
}
if ($LandGraph) {
    if ($DenRun -or $DenRunRehearse) { Write-Host '[climb] REFUSED: -LandGraph is the level up job''s own loop; the den run is a task of its own'; exit 1 }
    if ($LandGraph -match '\s') { Write-Host "[climb] REFUSED: -LandGraph '$LandGraph' has a space; the game's arguments are split on spaces"; exit 1 }
    if (-not (Test-Path (Join-Path $repoRoot $LandGraph) -PathType Leaf)) { Write-Host "[climb] REFUSED: -LandGraph: no file '$LandGraph' under the repository: build it with the world walk's graph verb (docs\world-walk.md)"; exit 1 }
    $levelUp = @($commands.LevelUp)
    $at = -1
    for ($i = 0; $i -lt $levelUp.Count; $i++) { if ($levelUp[$i] -like '-GameArgs:*') { $at = $i } }
    if ($at -lt 0) { Write-Host '[climb] REFUSED: the level up command has no -GameArgs: to add --autopilot-land-graph to'; exit 1 }
    $levelUp[$at] += " --autopilot-land-graph=$LandGraph"
    $commands.LevelUp = $levelUp
    Write-Host "[climb] land graph: $LandGraph (-LandGraph: the walks follow the land's way round past the attached tiles)"
}
$GameOption = @(Split-GameOptionList -GameOption $GameOption)
if ($GameOption.Count -gt 0) {
    $levelUp = @($commands.LevelUp)
    $at = -1
    for ($i = 0; $i -lt $levelUp.Count; $i++) { if ($levelUp[$i] -like '-GameArgs:*') { $at = $i } }
    if ($at -lt 0) { Write-Host '[climb] REFUSED: the level up command has no -GameArgs: to add -GameOption to'; exit 1 }
    # The options this launcher sets itself: each a switch passes, given or not (-Record's and -OneWindow's are added below), then every other one on the level up line.
    $own = [ordered]@{
        '--settings' = '-Settings'; '--autopilot-minutes' = '-Minutes'; '--autopilot-level' = '-TargetLevel'; '--fight-loot' = '-NoLoot'; '--autopilot-climber' = '-Climber'; '--ui-scale' = '-UiScale'
        '--autopilot-steer-dir' = '-SteerRun'; '--autopilot-steer-observe' = '-SteerRun'; '--autopilot-stop-file' = '-SteerRun'; '--autopilot-steer-orders' = '-SteerRun (-NoOrders)'
        '--autopilot-ladder-quests' = '-NoQuests or -Quests'; '--autopilot-buff-bot' = '-NoBuffBot'; '--autopilot-den-run' = '-DenRun'; '--autopilot-den-run-rehearse' = '-DenRunRehearse'
        '--autopilot-trial-ground' = '-TrialGround'; '--autopilot-trial-minutes' = '-TrialMinutes'; '--autopilot-start-quest' = '-StartQuest'; '--autopilot-hold-grounds' = '-HoldGrounds'
        '--autopilot-villa' = '-NoVilla'; '--autopilot-grounds-dir' = '-GroundsDir'; '--autopilot-finish' = '-Finish'; '--autopilot-land-graph' = '-LandGraph'
        '--video-sync-marker' = '-Record'; '--clean-hud' = '-Record'; '--video-chat' = '-Record'; '--video-timer' = '-Record'; '--video-cantrip-look' = '-Record'
        '--login-check' = '-OneWindow'; '--video-pace' = '-CreationPace'; '--climber-start-wait-file' = '-OneWindow -Record'; '--climber-recreate' = '-Recreate'; '--climber-resume' = '-OneWindow -Resume'
    }
    foreach ($m in [regex]::Matches($levelUp[$at], '(?<=^-GameArgs:|\s)--[a-z0-9-]+')) { if (-not $own.Contains($m.Value)) { $own[$m.Value] = '' } }
    $why = Get-GameOptionRefusal -GameOption $GameOption -Own $own -Catalog (Get-GameCatalogOptions -RepoRoot $repoRoot) -Rule 'the level up job''s rules'
    if (-not $why -and -not $SkipCreate -and -not $OneWindow -and ($GameOption -like '--autopilot-buff-bot-turn-file=*')) {
        $why = '-GameOption --autopilot-buff-bot-turn-file: the first journey of this start plays without a window, which waits for no turn and asks the buff bot at once: give -OneWindow, or -SkipCreate when it has been played'
    }
    if ($why) { Write-Host "[climb] REFUSED: $why"; exit 1 }
    foreach ($option in $GameOption) { $levelUp[$at] += " $option" }
    $commands.LevelUp = $levelUp
    Write-Host "[climb] game options: $($GameOption -join ' ') (-GameOption: passed to the level up job as given)"
}

# A watched character keeps the same career across worktrees. The character guid separates resets.
$sharedAvatar = $null
if ($SteerRun -and $who.SharedDesk) {
    $common = (& git -C $repoRoot rev-parse --path-format=absolute --git-common-dir).Trim()
    $sharedAvatar = Join-Path (Split-Path -Parent $common) 'cache/avatar'
    if (-not ($commands.LevelUp -match '--autopilot-stats-dir(?:=| )')) {
        $stats = Join-Path $sharedAvatar 'stats'
        $relativeStats = [IO.Path]::GetRelativePath($repoRoot, $stats)
        $statsArg = if ($relativeStats -notmatch '\s') { $relativeStats } else { $stats }
        if ($statsArg -notmatch '\s') {
            $commands.LevelUp = @($commands.LevelUp | ForEach-Object {
                if ($_ -like '-GameArgs:*') { "$_ --autopilot-stats-dir=$statsArg" } else { $_ }
            })
        }
        else { Write-Warning '[climb] The shared stats path contains spaces. Keeping stats beside the run.' }
    }
}

if (-not $OutDir) { $OutDir = Join-Path $repoRoot ('cache/m6/climb/' + (Get-Date).ToUniversalTime().ToString('yyyyMMddTHHmmssZ')) }
if ($Record) {
    # The recording (-Record): step 3 only, where the window exists. The marker is one white frame and a log line, for lining the take up with the log.
    $recordFolder = if ($RecordDir) { [IO.Path]::GetFullPath($RecordDir) } else { Join-Path $OutDir 'record' }
    Import-Module (Join-Path $PSScriptRoot 'WindowCapture.psm1') -Force
    $recordLimitSeconds = $(if ($OneWindow) { $oneWindowTimeout } else { $playTimeout }) + 600
    $levelUp = @($commands.LevelUp)
    $at = -1
    for ($i = 0; $i -lt $levelUp.Count; $i++) { if ($levelUp[$i] -like '-GameArgs:*') { $at = $i } }
    if ($at -lt 0) { Write-Host '[climb] REFUSED: the level up command has no -GameArgs: to add --video-sync-marker to'; exit 1 }
    $levelUp[$at] += ' --video-sync-marker --clean-hud --video-chat --video-timer=' + [Math]::Min($TargetLevel, $TimerLevel) + ' --video-cantrip-look' # the hero cut's screen: no diagnostic text, the taller chat, the clock to -TimerLevel, the cantrip looks
    $commands.LevelUp = $levelUp
}

$goFile = ''
$recordFirstBytes = 65536 # the take has frames once its first file passes this size (a 1080p keyframe at the recorder's 1800 kbit/s is larger; Lifestone's own threshold)
$recordLeadInSeconds = 3 # the character list on screen before the delete begins (Lifestone's own)
if ($OneWindow) {
    # M6 onscreen start: the one process, made from the level up command as finished above. With -Record the game holds at the character list until this script writes the go file, right after the recording begins.
    if ($Record) {
        $goFull = Join-Path $OutDir 'record-go'
        $goFile = if ($goFull.StartsWith($repoRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { $goFull.Substring($repoRoot.Length + 1).Replace('\', '/') } else { $goFull }
    }
    try { $commands.OneWindow = ConvertTo-ClimbOneWindowCommand -LevelUp @($commands.LevelUp) -TimeoutSeconds $oneWindowTimeout -Pace $CreationPace -WaitFile $goFile -Recreate:$Recreate -Resume:$Resume }
    catch { Write-Host "[climb] REFUSED: $($_.Exception.Message)"; exit 1 }
}

if ($PlanOnly) {
    if ($SkipCreate -and $who.Wren -and !$SoloResume) {
        if (Test-Path -LiteralPath (Join-Path $villaStore 'Qwinnie.started.json')) {
            Write-Host "[climb] villa cleanup needs review before resume in $villaStore"
        } elseif ($ClearVillaChests -or (Test-Path -LiteralPath (Join-Path $villaStore 'Qwinnie.next.json'))) {
            Write-Host '[climb] paired resume will archive and clear both villa chests once before login'
        }
    }
    $levelText = if ((& $fileDecides 'stop_at_level') -and -not $PSBoundParameters.ContainsKey('TargetLevel')) { "the settings file ($($settingsFile.Settings['stop_at_level']))" } else { "$TargetLevel" }
    $minutesPlan = if ((& $fileDecides 'stop_after_minutes') -and -not $PSBoundParameters.ContainsKey('Minutes')) { "the settings file ($($settingsFile.Settings['stop_after_minutes']))" } else { $minutesText }
    $lootText = if ((& $fileDecides 'loot') -and -not $NoLoot) { "the settings file ($($settingsFile.Settings['loot']))" } elseif ($NoLoot) { 'off (-NoLoot)' } else { 'on' }
    if ($SoloResume) {
        Write-Host "[climb] solo resume of an existing $($who.Name) without a Wren pairing"
    } elseif ($who.Wren) {
        Write-Host "[climb] Wren the Blurry: --scenario=wren-run --account=wren $(if ($SkipCreate) { '(resume pair)' } else { '--fresh-character (reset both characters)' })"
    }
    Write-Host "[climb] plan: character $Climber, minutes=$minutesPlan target_level=$levelText loot=$lootText quests=$(if ($NoQuests) { 'off (-NoQuests, the sprint)' } elseif ($Quests) { "$Quests (-Quests, the selection)" } else { 'the settings file' }) buff_bot=$(if ($NoBuffBot) { 'off (-NoBuffBot)' } else { 'on' })$(if ($DenRun) { ' den_run=on (-DenRun: the order; the level rule is not read)' })$(if ($SkipCreate) { ', steps 1-2 skipped (-SkipCreate)' })"
    if ($keptLine) { Write-Host "[climb] character: $keptLine" }
    if (-not $NoBuild) { Write-Host '[climb] build: dotnet build Lifestone.slnx --disable-build-servers -nologo' }
    if ($refreshGrounds) { Write-Host "[climb] grounds: brought up to date first: tools\grounds-ready.ps1 -Her $Climber" }
    Write-Host "[climb] $(Set-ClimbSettingsFile -UserData (Get-ClimbUserDataFolder -RepoRoot $repoRoot) -Climber $Climber -Template $settingsTemplate -Fresh:$fresh -PlanOnly)"
    if ($OneWindow) {
        Write-Host "[climb] one window: pwsh $(ConvertTo-ClimbArgumentString $commands.OneWindow)"
        Write-Host "[climb] one window: $(if ($Resume) { "the living $($who.Name) entered, what is left of" } else { "the creation through the retail screens (pace $($CreationPace.ToString('0.###', [Globalization.CultureInfo]::InvariantCulture)) s)," }) the start-up journey, the game's gate, then the level up job, in one process (hard stop $oneWindowTimeout s)"
    }
    else {
        Write-Host "[climb] step 1 create:  dotnet $(ConvertTo-ClimbArgumentString $commands.Create)$(if ($SkipCreate) { '   (skipped)' })"
        Write-Host "[climb] step 2 journey: dotnet $(ConvertTo-ClimbArgumentString $commands.Journey)$(if ($SkipCreate) { '   (skipped)' })"
        Write-Host "[climb] step 3 level-up: pwsh $(ConvertTo-ClimbArgumentString $commands.LevelUp)"
    }
    if ($TrialGround) { Write-Host "[climb] trial: ground=$TrialGround minutes=$TrialMinutes (-TrialGround: the level up job hunts it in place of the ladder's rung for $TrialMinutes minutes of fight time from her first kill there, then returns; the game refuses it by name if a rule fails)" }
    if ($Record) {
        $planArgs = Get-WindowRecordingArguments -Hwnd '<hwnd>' -LimitSeconds $recordLimitSeconds -SegmentSeconds $RecordSegmentSeconds -Folder $recordFolder
        if ($OneWindow) { Write-Host "[climb] record: on (-Record), the one window from the character screen on: the game window itself by ffmpeg gfxcapture (tools\WindowCapture.psm1); dir=$recordFolder segment_s=$RecordSegmentSeconds; --video-sync-marker --clean-hud --video-chat --video-timer=$([Math]::Min($TargetLevel, $TimerLevel)) --video-cantrip-look in the game arguments; the game holds at the character list until the go file $goFile is written, right after the recording begins (<hwnd> is a placeholder)" }
        else { Write-Host "[climb] record: on (-Record), step 3 only: the game window itself by ffmpeg gfxcapture (tools\WindowCapture.psm1); dir=$recordFolder segment_s=$RecordSegmentSeconds; --video-sync-marker --clean-hud --video-chat --video-timer=$([Math]::Min($TargetLevel, $TimerLevel)) --video-cantrip-look in the game arguments; the window is found after step 3 starts (<hwnd> is a placeholder)" }
        Write-Host "[climb] record: ffmpeg $(ConvertTo-ClimbArgumentString $planArgs)"
    }
    else { Write-Host '[climb] record: off (no -Record)' }
    if ($OneWindow) { Write-Host '[climb] rule: the level up job starts in the window only when the game''s gate reads the creation''s template=ok granted=0 and the journey''s ok=true cheat_free=yes granted=0 place=0 recovery_place=0 (climber start: gate level_up=allowed); this script reads the same lines from the one log and reports a disagreement as a finding; the backend is the lead''s (refused unless up with the mod ready); report-only (D27)' }
    else { Write-Host '[climb] rule: step 3 starts only when step 1 read granted=0 and step 2 read cheat_free=yes granted=0 place=0 recovery_place=0 in this run; the backend is the lead''s (refused unless up with the mod ready); report-only (D27)' }
    Write-Host '[climb] -PlanOnly: nothing was started'
    exit 0
}

# --- the toolchain, as the gate sets it ---
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'; $env:DOTNET_NOLOGO = '1'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'; $env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
Import-Module (Join-Path $PSScriptRoot 'lib/Toolchain.psm1') -Force -DisableNameChecking
Import-Module (Join-Path $PSScriptRoot 'lib/GateHost.psm1') -Force -DisableNameChecking
$env:DOTNET_ROOT = Find-LifestoneDotnetRoot -DotnetRoot ''
$env:PATH = "$($env:DOTNET_ROOT)$([IO.Path]::PathSeparator)$env:PATH"
$env:LIFESTONE_DOTNET_ROOT = $env:DOTNET_ROOT
$dotnetExe = Join-Path $env:DOTNET_ROOT (Get-LifestoneExe)

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$climbLog = Join-Path $OutDir 'climb.log'
function Write-Climb([string] $Line) { Write-Host $Line; Add-Content -LiteralPath $climbLog -Value $Line -Encoding utf8 }

function Stop-Climb([string] $Message, [int] $Code = 1) {
    Write-Climb "[climb] REFUSED: $Message"
    exit $Code
}

function Get-ClimbIsolatedLogsFolder {
    # -IsolateUserData points Windows at cache/godot/roaming (APPDATA) and macOS/Linux at cache/godot/home (HOME, under Library/Application Support) — the same rule as tools/play.ps1.
    if (([System.Environment]::OSVersion.Platform -eq 'Win32NT')) { return Join-Path $repoRoot 'cache/godot/roaming/Godot/app_userdata/Lifestone/logs' }
    return Join-Path $repoRoot 'cache/godot/home/Library/Application Support/Godot/app_userdata/Lifestone/logs'
}

if ($Record) {
    # Fail loudly, before anything starts, when the recording cannot work.
    $ffmpegCheck = Test-WindowCaptureFfmpeg
    if ($ffmpegCheck.Problems.Count -gt 0) { Stop-Climb ($ffmpegCheck.Problems -join '; ') }
    Write-Climb "[climb] record: on, $(if ($OneWindow) { 'the one window from the character screen on' } else { 'step 3 only' }): ffmpeg gfxcapture on the game window, $RecordSegmentSeconds s files in $recordFolder"
}

# --- the backend is the lead's: read its state (read-only), never start or stop it ---
$runtime = Find-LifestoneServerRuntime -RepoRoot $repoRoot
Import-Module (Join-Path (Split-Path -Parent $runtime) 'lib/LifestoneServer.psm1') -Force -DisableNameChecking
$state = Get-LsBackendState (Get-LsConfig)
if (-not ([bool]$state.Ace -and [bool]$state.ModReady)) { Stop-Climb 'the backend is not up with the Lifestone mod ready; the lead starts it (this script never starts or stops it)' }
Write-Climb "[climb] start out=$OutDir minutes=$minutesText target_level=$TargetLevel skip_create=$([bool]$SkipCreate) one_window=$([bool]$OneWindow) quests=$(if ($NoQuests) { 'off' } elseif ($Quests) { $Quests } else { 'the settings file' }) buff_bot=$(if ($NoBuffBot) { 'off' } else { 'on' })"
if ($keptLine) { Write-Climb "[climb] character: $keptLine" }
if ($SteerRun) {
    # The clean way to end a watched run early: the game looks for this file every 5 s. One left from an earlier run would end this one at once.
    $stopFile = Join-Path $repoRoot "cache/avatar/$SteerRun/stop"
    if (Test-Path -LiteralPath $stopFile) { Stop-Climb "a stop file is already there and would end the run at once: $stopFile" }
    Write-Climb "[climb] stop file: $stopFile"
    if ($sharedAvatar -and $SteerRun -match '^[A-Za-z0-9][A-Za-z0-9_-]*$') {
        $desk = Split-Path -Parent $stopFile
        $sharedDesk = Join-Path $sharedAvatar $SteerRun
        # A page started before this worktree existed can see its first run through the common root.
        # Keep the local path for the game's controls and never replace a desk or reuse another run's inbox.
        if ([IO.Path]::GetFullPath($desk) -ne [IO.Path]::GetFullPath($sharedDesk) -and !(Test-Path -LiteralPath $desk)) {
            try {
                if (Test-Path -LiteralPath $sharedDesk) { $sharedDesk += '-' + [guid]::NewGuid().ToString('N').Substring(0, 8) }
                New-Item -ItemType Directory -Force -Path (Split-Path -Parent $desk) | Out-Null
                New-Item -ItemType Directory -Force -Path $sharedAvatar -ErrorAction Stop | Out-Null
                New-Item -ItemType Directory -Path $sharedDesk -ErrorAction Stop | Out-Null
                $type = if ($IsWindows) { 'Junction' } else { 'SymbolicLink' }
                New-Item -ItemType $type -Path $desk -Target $sharedDesk -ErrorAction Stop | Out-Null
                Write-Climb "[climb] gear page: $desk -> $sharedDesk"
            }
            catch { Write-Warning "[climb] Cannot register the new desk in the main checkout. Using local discovery. $($_.Exception.Message)" }
        }
    }
}

# Which code this is, so a fault of the merge can be told from a fault of the climb.
Write-Climb "[climb] build commit=$((& git -C $repoRoot rev-parse HEAD).Trim()) parents=$((& git -C $repoRoot log -1 --format=%P).Trim()) dirty_files=$(@(& git -C $repoRoot status --porcelain).Count)"
foreach ($branch in @('m6/8', 'm6/avatar')) {
    # A clone without the branch (a shallow or single-branch one) has nothing to read: name it absent, never stop the climb over this diagnostic.
    $branchHead = ''
    & git -C $repoRoot rev-parse --verify -q $branch 2>$null | ForEach-Object { $branchHead = "$_".Trim() }
    if (-not $branchHead) { Write-Climb "[climb] source $branch=absent in_build=n/a"; continue }
    & git -C $repoRoot merge-base --is-ancestor $branch HEAD
    $inBuild = if ($LASTEXITCODE -eq 0) { 'yes' } else { 'no' }
    Write-Climb "[climb] source $branch=$branchHead in_build=$inBuild"
}

function Invoke-ClimbProcess {
    <#
      Runs one child with its output in $LogFile (stderr in $LogFile.err, appended after); kills its tree at the timeout. Returns @{ ExitCode; TimedOut; Seconds }.
      -GoFile (-OneWindow -Record): written once the recording has begun, or once no window was found, so the game's hold at the character list ends either way.
    #>
    param([string] $Exe, [string[]] $Arguments, [string] $LogFile, [int] $TimeoutSeconds, [switch] $Record, [string] $GoFile = '')
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $p = Start-Process -FilePath $Exe -ArgumentList (ConvertTo-ClimbArgumentString $Arguments) -WorkingDirectory $repoRoot -NoNewWindow -PassThru -RedirectStandardOutput $LogFile -RedirectStandardError "$LogFile.err"
    $timedOut = $false
    if ($Record) {
        # This run's game window (its command line holds the sync marker), stable for 5 s; none within 180 s and the run goes on unrecorded.
        $window = Find-LifestoneGameWindow -CommandLineLike '--video-sync-marker' -StableSeconds 5 -TimeoutSeconds 180
        if ($window) { $script:recording = Start-WindowRecording -FfmpegPath $ffmpegCheck.Path -Window $window -LimitSeconds $recordLimitSeconds -SegmentSeconds $RecordSegmentSeconds -Folder $recordFolder -Label 'climb' }
        else { Write-Climb '[climb] record: no game window within 180 s; the run goes on unrecorded' }
        if ($GoFile -and $window) {
            # The live try of 2026-11-19 (20:17 UTC): the go file went with ffmpeg's start, and the take's first frame was already the profession page (the character list, the delete and the heritage page unrecorded).
            # The go waits for frames in the first file (its size past one keyframe's worth), then a lead-in holds the character list on screen.
            $first = Join-Path $recordFolder 'rec-000.ts'
            $deadline = [DateTime]::UtcNow.AddSeconds(30)
            while ([DateTime]::UtcNow -lt $deadline -and -not ((Test-Path -LiteralPath $first) -and (Get-Item -LiteralPath $first).Length -ge $recordFirstBytes)) { Start-Sleep -Milliseconds 250 }
            $bytes = if (Test-Path -LiteralPath $first) { (Get-Item -LiteralPath $first).Length } else { 0 }
            Write-Climb "[climb] record: frames in the take: $(if ($bytes -ge $recordFirstBytes) { 'yes' } else { 'not seen within 30 s' }) ($bytes bytes in rec-000.ts); the character list holds $recordLeadInSeconds s more on screen"
            Start-Sleep -Seconds $recordLeadInSeconds
        }

        if ($GoFile) {
            $goPath = if ([IO.Path]::IsPathRooted($GoFile)) { $GoFile } else { Join-Path $repoRoot $GoFile }
            Set-Content -LiteralPath $goPath -Value ((Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ss.fffZ')) -Encoding utf8
            Write-Climb "[climb] record: the go file is written ($(if ($window) { 'the recording has begun' } else { 'no recording' })): the game's creation begins"
        }
    }
    while (-not $p.WaitForExit(30000)) {
        Write-Host "[climb]   ... $([int]$clock.Elapsed.TotalSeconds) s"
        if ($clock.Elapsed.TotalSeconds -ge $TimeoutSeconds) { $timedOut = $true; try { $p.Kill($true) } catch { }; break }
    }
    $p.WaitForExit()
    if (Test-Path -LiteralPath "$LogFile.err") { Add-Content -LiteralPath $LogFile -Value (Get-Content -LiteralPath "$LogFile.err" -Raw) -Encoding utf8; Remove-Item -LiteralPath "$LogFile.err" -Force }
    return @{ ExitCode = $(if ($timedOut) { -1 } else { $p.ExitCode }); TimedOut = $timedOut; Seconds = $clock.Elapsed.TotalSeconds }
}

function Read-ClimbLog {
    <#
      A step's log, and, when a line the climb reads is not in it, those lines from the isolated user data's own log (--log-copies keeps Info lines off the console there: the lines read are only the climb's).
    #>
    param([string] $LogFile, [datetime] $Since, [string[]] $Needed, [string] $Patterns)
    $text = Get-Content -LiteralPath $LogFile -Raw
    if (@($Needed | Where-Object { $text -notmatch [regex]::Escape($_) }).Count -gt 0) {
        $logs = Get-ClimbIsolatedLogsFolder
        if (Test-Path -LiteralPath $logs) {
            $files = @(Get-ChildItem -LiteralPath $logs -File -Filter 'lifestone*.log' | Where-Object { $_.LastWriteTime -ge $Since.AddSeconds(-5) } | Sort-Object LastWriteTime)
            if ($files.Count -gt 0) {
                # Never mix a partial console transcript with a second copy of the same sprint.
                if ($RequireM6) { $text = '' }
                $text += "`n" + ((Select-String -LiteralPath $files.FullName -Pattern $Patterns | ForEach-Object { $_.Line }) -join "`n")
            }
        }
    }
    return $text
}

# One start at a time on the account, until this one has ended.
$hold = Lock-ClimbAccount -Who $who -Folder (Join-Path $runtime 'climbers') -Run "logs in $OutDir, begun $((Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ')), process $PID$(if ($SteerRun) { ", ended cleanly by the file $stopFile" })"
if ($hold.Refusal) { Stop-Climb $hold.Refusal }

$total = [Diagnostics.Stopwatch]::StartNew()
$create = $null; $journey = $null; $levelUp = $null; $failed = $false
$displayHold = $null
$recording = $null
$wren = $null
$wrenLock = $null
$oldWrenDirectory = $env:LIFESTONE_WREN_DIR
$oldWrenRun = $env:LIFESTONE_WREN_RUN
try {
    if (-not $NoBuild) {
        Write-Climb '[climb] build: dotnet build Lifestone.slnx --disable-build-servers -nologo'
        $b = Invoke-ClimbProcess $dotnetExe @('build', (Join-Path $repoRoot 'Lifestone.slnx'), '--disable-build-servers', '-nologo') (Join-Path $OutDir 'build.log') 1200
        if ($b.ExitCode -ne 0) { throw "the build failed (exit code $($b.ExitCode)); see $(Join-Path $OutDir 'build.log')" }
    }
    # Steps 1 and 2 run the headless host with --no-build and step 3 the game with -NoBuild: each build in place must be this checkout's (docs/development.md, "The build stamp").
    Import-Module (Join-Path $PSScriptRoot 'lib/BuildStamp.psm1') -Force -DisableNameChecking
    foreach ($target in @(@($(if ($who.Wren -or (-not $SkipCreate -and -not $OneWindow)) { 'headless' }), 'game') | Where-Object { $_ })) {
        $stamp = Test-LifestoneBuildStamp -RepoRoot $repoRoot -Target $target
        Write-Climb "[climb] build stamp: $($stamp.Line)$(if (-not $stamp.Ok -and $AllowStaleBuild) { ' (run all the same: -AllowStaleBuild)' })"
        if (-not $stamp.Ok -and -not $AllowStaleBuild) { throw "$($stamp.Refusal) (or give -AllowStaleBuild)" }
    }

    if ($refreshGrounds) {
        Write-Climb "[climb] grounds: bringing $groundsFull up to date (tools\grounds-ready.ps1 -Her $Climber); stale walk proofs take some seconds each"
        $prepare = @('-NoProfile', '-File', (Join-Path $PSScriptRoot 'grounds-ready.ps1'), '-Her', $Climber)
        if ($discover.Count) {
            $prepare += @('-Discover', '-Only', ($discover -join ','))
            if ($LandGraph) { $prepare += @('-LandGraph', $LandGraph) }
        }
        $g = Invoke-ClimbProcess $pwshExe $prepare (Join-Path $OutDir 'grounds-ready.log') 21600
        if ($g.ExitCode -ne 0) { throw "the grounds could not be brought up to date (exit code $($g.ExitCode)); see $(Join-Path $OutDir 'grounds-ready.log')" }
    }

    if ($SoloResume) {
        if (Test-Path -LiteralPath (Join-Path $runtime 'wren/current')) {
            throw 'A Wren pairing exists. Resume the pair without -SoloResume.'
        }
        $env:LIFESTONE_WREN_DIR = $null
        $env:LIFESTONE_WREN_RUN = $null
        Write-Climb "[climb] solo resume of an existing $($who.Name) without a Wren pairing"
    } elseif ($who.Wren) {
        # A single work order survives a resumed climb. Fresh characters get a new directory.
        $root = Join-Path $runtime 'wren'
        [void][IO.Directory]::CreateDirectory($root)
        $wrenLock = [IO.File]::Open((Join-Path $root 'active.lock'), 'OpenOrCreate', 'ReadWrite', 'None')
        $cfg = Get-LsConfig
        $accounts = @(Get-LsSecretsAccounts (Get-LsSecrets $cfg))
        if ('wren' -cnotin $accounts.Key) {
            if ($SkipCreate) { throw 'Cannot resume Wren without her account. Start the pair on a fresh climb.' }
            [void](Add-LsAccount -Cfg $cfg -Name 'wren')
        }
        $current = Join-Path $root 'current'
        if ($SkipCreate) {
            $run = [guid]::Parse([IO.File]::ReadAllText($current)).ToString('N')
            $cleanup = Invoke-VillaResume -Runtime $runtime -Store $villaStore -Pair $run -ClearVillaChests:$ClearVillaChests -UserData (Get-ClimbUserDataFolder -RepoRoot $repoRoot)
            if ($cleanup) { Write-Climb "[climb] $cleanup" }
        } else {
            $run = [guid]::NewGuid().ToString('N')
        }
        $office = Join-Path $root $run
        [void][IO.Directory]::CreateDirectory($office)
        $env:LIFESTONE_WREN_DIR = $office
        $assembly = Get-LifestoneHeadlessAssembly $repoRoot
        $arguments = @(('"' + $assembly + '"'), '--scenario=wren-run', '--account=wren')
        if (-not $SkipCreate) { $arguments += '--fresh-character' }
        $token = [guid]::NewGuid().ToString('N')
        $env:LIFESTONE_WREN_RUN = $token
        $wrenLog = Join-Path $OutDir 'wren.log'
        Write-Climb "[climb] starting Wren the Blurry (resume=$([bool]$SkipCreate))"
        $startWren = @{
            FilePath = $dotnetExe
            ArgumentList = $arguments
            WorkingDirectory = $repoRoot
            PassThru = $true
            RedirectStandardOutput = $wrenLog
            RedirectStandardError = "$wrenLog.err"
        }
        if ($IsWindows) { $startWren.WindowStyle = 'Hidden' }
        $wren = Start-Process @startWren
        $wait = [Diagnostics.Stopwatch]::StartNew()
        while (-not (Test-Path -LiteralPath (Join-Path $office "ready-$token"))) {
            if ($wren.HasExited -or $wait.Elapsed.TotalSeconds -ge $HeadlessTimeoutSeconds) {
                throw "Wren did not reach her workshop. See $wrenLog"
            }
            Start-Sleep -Milliseconds 500
        }
        [IO.File]::WriteAllText($current, $run)
    }

    # The climber's settings file from her template, on a fresh run or when she has none (docs/session.md section 220); the game writes the first file of a climber with no template. After every refusal of this script's own, so that a start
    # which makes nobody leaves the file as it was.
    Write-Climb "[climb] $(Set-ClimbSettingsFile -UserData (Get-ClimbUserDataFolder -RepoRoot $repoRoot) -Climber $Climber -Template $settingsTemplate -Fresh:$fresh)"

    if ($OneWindow) {
        # M6 onscreen start: the three steps in one process and one window; the verdict lines are read from its one log.
        Write-Climb "[climb] one window: pwsh $(ConvertTo-ClimbArgumentString $commands.OneWindow)"
        if ($TrialGround) { Write-Climb "[climb] trial: ground=$TrialGround minutes=$TrialMinutes (the log's 'ladder: trial:' lines say whether it started, every return and its end)" }
        if (-not $NoDisplayHold) {
            $before = Get-GateDisplayState
            Write-Climb "[climb] display preflight: $($before.Detail)"
            if ($before.State -ne 'Enabled') { [void](Invoke-GateDisplayWake) }
            $displayHold = Start-GateDisplayHold -Folder $OutDir
            Write-Climb "[climb] display hold: $(if ($displayHold) { 'on' } else { 'did not start' })"
        }
        $stepStart = Get-Date
        $oneLog = Join-Path $OutDir 'one-window.log'
        $r = Invoke-ClimbProcess $pwshExe $commands.OneWindow $oneLog ($oneWindowTimeout + 120) -Record:$Record -GoFile $goFile
        $text = Read-ClimbLog -LogFile $oneLog -Since $stepStart -Needed @('climber start: gate level_up=', 'autopilot done ok=', '[ladder] at=done', 'autopilot start: ') -Patterns '\[climber\] verdict|climber start: |journey done ok=|journey climber cheat_free=|\[ladder\] at=|autopilot done ok=|autopilot cycle n=|autopilot start: |autopilot abandoned|autopilot order: '
        $create = Get-ClimbCreateVerdict -Text $text -ExitCode $r.ExitCode -OneWindow
        Write-Climb "[climb] step 1 (in the window) ok=$($create.Ok) $($create.Line)$(if ($create.Why) { ' WHY: ' + $create.Why })"
        $said = Get-ClimbStartFailure -Text $text
        if ($said) { Write-Climb "[climb] the game says: $said" }
        $journey = Get-ClimbJourneyVerdict -Text $text -ExitCode $r.ExitCode -OneWindow
        Write-Climb "[climb] step 2 (in the window) ok=$($journey.Ok) $($journey.Line)$(if ($journey.Why) { ' WHY: ' + $journey.Why })"
        $gameGate = Get-ClimbGameGate -Text $text
        $gate = Test-ClimbMayLevelUp -Create $create -Journey $journey
        Write-Climb "[climb] gate: game=$(if ($gameGate.Word) { $gameGate.Word } else { 'no line' }) script=$(if ($gate.Allowed) { 'allowed' } else { 'refused' })$(if ($gate.Why) { ' WHY: ' + $gate.Why })"
        if (($gameGate.Word -eq 'allowed') -ne [bool]$gate.Allowed) {
            $failed = $true
            Write-Climb "[climb] FINDING: the game's gate and this script's rule disagree on the same log: game '$($gameGate.Line)'; script $(if ($gate.Allowed) { 'allowed' } else { 'refused: ' + $gate.Why })"
        }
        if ($gameGate.Word -eq 'allowed') {
            $levelUp = Get-ClimbLevelUpVerdict -Text $text -ExitCode $r.ExitCode
            Write-Climb "[climb] step 3 (in the window) ok=$($levelUp.Ok) $($levelUp.Line)$(if ($levelUp.Why) { ' WHY: ' + $levelUp.Why })"
            if (-not $levelUp.Ok) { $failed = $true }
        }
        else {
            $failed = $true
            Write-Climb "[climb] REFUSED step 3: the game's gate did not allow the level up job ($(if ($gameGate.Line) { $gameGate.Line } else { 'no gate line: the run ended before it; exit code ' + $r.ExitCode }))"
        }
        if ($RequireM6) {
            $proof = Get-ClimbM6Verdict -Text $text -ExitCode $r.ExitCode -TargetLevel $TargetLevel
            $proof | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $OutDir 'm6-verdict.json') -Encoding utf8
            if ($null -ne $proof.TimeTo80Seconds) { Write-Climb "[climb] M6 from creation to level 80 in $($proof.TimeTo80Seconds) seconds" }
            Write-Climb "[climb] M6 ok=$($proof.Ok) level=$($proof.Level) wand=$($proof.Wand) villa=$($proof.Villa) $($proof.Why)"
            if (-not $proof.Ok) { $failed = $true }
        }
    }
    elseif ($SkipCreate) {
        Write-Climb '[climb] WARN -SkipCreate: steps 1 and 2 are skipped; their granted, place and recovery_place counts are NOT in the sum, and nothing here proves the character was never granted or placed'
    }
    else {
        Write-Climb "[climb] step 1 create: dotnet $(ConvertTo-ClimbArgumentString $commands.Create)"
        $r1 = Invoke-ClimbProcess $dotnetExe $commands.Create (Join-Path $OutDir 'step1-create.log') $HeadlessTimeoutSeconds
        $text = Get-Content -LiteralPath (Join-Path $OutDir 'step1-create.log') -Raw
        $create = Get-ClimbCreateVerdict -Text $text -ExitCode $r1.ExitCode
        Write-Climb "[climb] step 1 ok=$($create.Ok) $($create.Line)$(if ($create.Why) { ' WHY: ' + $create.Why })"
        $said = if ($create.Ok) { '' } else { Get-ClimbStartFailure -Text $text }
        if ($said) { Write-Climb "[climb] step 1 says: $said" }

        Write-Climb "[climb] step 2 journey: dotnet $(ConvertTo-ClimbArgumentString $commands.Journey)"
        if ($create.Ok) {
            $r2 = Invoke-ClimbProcess $dotnetExe $commands.Journey (Join-Path $OutDir 'step2-journey.log') $HeadlessTimeoutSeconds
            $journey = Get-ClimbJourneyVerdict -Text (Get-Content -LiteralPath (Join-Path $OutDir 'step2-journey.log') -Raw) -ExitCode $r2.ExitCode
            Write-Climb "[climb] step 2 ok=$($journey.Ok) $($journey.Line)$(if ($journey.Why) { ' WHY: ' + $journey.Why })"
        }
        else { Write-Climb '[climb] step 2 not run: step 1 did not finish ok' }

        $gate = Test-ClimbMayLevelUp -Create $create -Journey $journey
        if (-not $gate.Allowed) { $failed = $true; Write-Climb "[climb] REFUSED step 3: $($gate.Why)" }
    }

    if (-not $failed -and -not $OneWindow) {
        Write-Climb "[climb] step 3 level-up: pwsh $(ConvertTo-ClimbArgumentString $commands.LevelUp)"
        if ($TrialGround) { Write-Climb "[climb] trial: ground=$TrialGround minutes=$TrialMinutes (the log's 'ladder: trial:' lines say whether it started, every return and its end)" }
        if (-not $NoDisplayHold) {
            $before = Get-GateDisplayState
            Write-Climb "[climb] display preflight: $($before.Detail)"
            if ($before.State -ne 'Enabled') { [void](Invoke-GateDisplayWake) }
            $displayHold = Start-GateDisplayHold -Folder $OutDir
            Write-Climb "[climb] display hold: $(if ($displayHold) { 'on' } else { 'did not start' })"
        }
        $stepStart = Get-Date
        $r3 = Invoke-ClimbProcess $pwshExe $commands.LevelUp (Join-Path $OutDir 'step3-levelup.log') ($playTimeout + 120) -Record:$Record
        $text = Get-Content -LiteralPath (Join-Path $OutDir 'step3-levelup.log') -Raw
        if ($text -notmatch 'autopilot done ok=') {
            # --log-copies keeps Info lines off the console: the isolated user data's own log has them (the lines read are only the climb's).
            $logs = Get-ClimbIsolatedLogsFolder
            if (Test-Path -LiteralPath $logs) {
                $files = @(Get-ChildItem -LiteralPath $logs -File -Filter 'lifestone*.log' | Where-Object { $_.LastWriteTime -ge $stepStart.AddSeconds(-5) } | Sort-Object LastWriteTime)
                if ($files.Count -gt 0) { $text += "`n" + ((Select-String -LiteralPath $files.FullName -Pattern '\[ladder\] at=|autopilot done ok=|autopilot cycle n=' | ForEach-Object { $_.Line }) -join "`n") }
            }
        }
        $levelUp = Get-ClimbLevelUpVerdict -Text $text -ExitCode $r3.ExitCode
        Write-Climb "[climb] step 3 ok=$($levelUp.Ok) $($levelUp.Line)$(if ($levelUp.Why) { ' WHY: ' + $levelUp.Why })"
        if (-not $levelUp.Ok) { $failed = $true }
    }
}
catch {
    $failed = $true
    Write-Climb "[climb] ERROR $($_.Exception.Message)"
}
finally {
    $hold.Lock.Dispose()
    if ($wren -and -not $wren.HasExited) {
        [IO.File]::WriteAllText((Join-Path $office "stop-$token"), 'logout')
        if (-not $wren.WaitForExit(30000)) { Write-Climb '[climb] Wren has not confirmed logout. Check wren.log.' }
    }
    if ($wrenLock) { $wrenLock.Dispose() }
    $env:LIFESTONE_WREN_DIR = $oldWrenDirectory
    $env:LIFESTONE_WREN_RUN = $oldWrenRun
    if ($Record) { Stop-WindowRecording -Recording $recording -Label 'climb' } # the recording's module is loaded only with -Record: without it the call was an unknown command, the display hold below was skipped and a clean climb exited 1 (live 2026-11-18, the Redoubt tests)
    if ($Record) { $found = Get-WindowRecordingFiles -Folder $recordFolder; Write-Climb "[climb] recording=$recordFolder files=$($found.Count) bytes=$($found.Bytes)" }
    Stop-GateDisplayHold $displayHold
}

$verdict = Format-ClimbVerdict -Create $create -Journey $journey -LevelUp $levelUp -Minutes $total.Elapsed.TotalMinutes
Write-Climb $verdict
Write-Climb '[climb] the backend was left as it was (the lead stops it)'
exit $(if ($failed) { 1 } else { 0 })

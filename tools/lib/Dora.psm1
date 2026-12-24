# tools\dora.ps1's pure parts (docs/session.md section 219): the command lines and the checks of her status pictures, grounds and bind. Nothing here starts a process or reads the backend.

Set-StrictMode -Version Latest

# The desk rewrites status.json every 2 s and on a change (--autopilot-steer-dir). A picture older than this many seconds is of a game that is not running.
$script:StatusFreshSeconds = 60

function Get-DoraStatus {
    <# A steer desk's status.json as an object, or $null when the file is absent or unreadable (the desk replaces it by a move, so a read can meet no file). #>
    param([string] $Path)
    if (-not $Path -or -not (Test-Path -LiteralPath $Path)) { return $null }
    try { return (Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json) } catch { return $null }
}

function Get-DoraField {
    <# A nested property by its path ('place.ground_key'), or $null when any part is missing. #>
    param($Object, [string] $Path)
    $at = $Object
    foreach ($name in ($Path -split '\.')) {
        if ($null -eq $at -or -not $at.PSObject.Properties[$name]) { return $null }
        $at = $at.$name
    }
    return $at
}

function Test-DoraStatusLive {
    <# True when the picture says its character is in the world and was written within the freshness window of -Now (UTC). #>
    param($Status, [datetime] $Now)
    if ($null -eq $Status) { return $false }
    if ((Get-DoraField $Status 'session.phase') -ne 'InWorld') { return $false }
    # ConvertFrom-Json reads an ISO time as a DateTime; an older PowerShell leaves the text.
    $raw = Get-DoraField $Status 'at_utc'
    $at = [datetime]::MinValue
    if ($raw -is [datetime]) { $at = $raw.ToUniversalTime() }
    elseif (-not [datetime]::TryParse([string]$raw, [Globalization.CultureInfo]::InvariantCulture, [Globalization.DateTimeStyles]'AdjustToUniversal, AssumeUniversal', [ref] $at)) { return $false }
    return ($Now - $at).TotalSeconds -le $script:StatusFreshSeconds
}

function Get-DoraGround {
    <#
      A ground by its key, for the launcher's checks: Found, Generated, Landblocks (numbers) and Refusal ('' when a run may hunt it). A hand profile (-ProfilesDir\<key>.json) wins, as in the game
      (docs/session.md section 217.6). Else the key is looked up in -GroundsDir, the folder --autopilot-grounds-dir names: <key>\<key>.json with its <key>.proof.json. A generated ground is refused
      by name when its proof is absent, is for another text or names a refusal: the game takes no such ground (GeneratedGrounds.Check), so the hunt order would be refused in the world.
      The land graph's version is the game's own check (GeneratedGrounds.LandGraphRefusal) and is not read here. RecallOnly lists the plates of a proof she leaves only by Lifestone Recall (its
      leave_by_recall field, GeneratedGrounds.ProofJson): the game takes such a ground only with --leave-by-recall=on (docs/session.md section 217.4, "Leaving by recall").
    #>
    param([string] $Key, [string] $ProfilesDir, [string] $GroundsDir = '')
    $ground = @{ Found = $false; Generated = $false; Landblocks = @(); Refusal = ''; RecallOnly = @() }
    if (-not $Key) { return $ground }
    $file = Join-Path $ProfilesDir "$Key.json"
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) {
        if (-not $GroundsDir) { return $ground }
        $file = Join-Path (Join-Path $GroundsDir $Key) "$Key.json"
        if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { return $ground }
        $ground.Generated = $true
    }
    $text = Get-Content -LiteralPath $file -Raw
    $ground.Found = $true
    $ground.Landblocks = @((ConvertFrom-Json $text).landblocks | ForEach-Object { if ("$_" -match '^0x([0-9A-Fa-f]{1,4})') { [Convert]::ToInt32($Matches[1], 16) } })
    if (-not $ground.Generated) { return $ground }
    $proofFile = Join-Path (Join-Path $GroundsDir $Key) "$Key.proof.json"
    if (-not (Test-Path -LiteralPath $proofFile -PathType Leaf)) { $ground.Refusal = "no proof stands beside the profile ($Key.proof.json)"; return $ground }
    try { $proof = Get-Content -LiteralPath $proofFile -Raw | ConvertFrom-Json } catch { $ground.Refusal = "the proof is not JSON ($Key.proof.json)"; return $ground }
    # The proof is made for the profile's text with its line ends as \n (GeneratedGrounds.Sha256).
    $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($text.Replace("`r`n", "`n"))))
    if ([string](Get-DoraField $proof 'profile_sha256') -ne $hash) { $ground.Refusal = "the profile's text is not the one its proof was made for"; return $ground }
    $refusals = @(Get-DoraField $proof 'refusals' | Where-Object { $_ })
    if ($refusals.Count -gt 0) { $ground.Refusal = $refusals -join '; ' }
    $recall = Get-DoraField $proof 'leave_by_recall'
    if ($recall) { $ground.RecallOnly = @(Get-DoraField $recall 'plates' | Where-Object { $_ }) }
    return $ground
}

function Get-DoraBindVerdict {
    <#
      After the build's log off: why her bind is not saved in the shard, or '' when it is. -Verdict is the build's verdict line (bound=, tied=, bound_at=<the landblock she bound in>); -Rows are the
      character's saved lifestone rows, each '<position type> <cell, hex>' (ace_shard.biota_properties_position). ACE's Sanctuary is position type 4 (a lifestone's use; where a death sends her) and
      its LinkedLifestone is 15 (Lifestone Tie; what Lifestone Recall reads): ACE.Entity/Enum/Properties/PositionType.cs, WorldObject_Magic.cs 972 and 1089. bound=yes needs row 4 in that landblock;
      tied=yes needs row 15 there too; with -Hop the tie is needed, since the recall home is her one way back from inside a ground. tied=on-foot is a role that casts nothing in the field and goes home by /lifestone or on foot (DoraBuild.TiedOnFoot).
    #>
    param([string] $Verdict, [string[]] $Rows = @(), [switch] $Hop)
    $read = @{}
    foreach ($name in 'bound', 'tied', 'bound_at') { $read[$name] = if ($Verdict -match "(?:^|\s)$name=(\S+)") { $Matches[1] } else { '' } }
    if ($read.bound -ne 'yes') { return "bind: the build's verdict does not say bound=yes (bound='$($read.bound)')" }
    if ($Hop -and $read.tied -notin 'yes', 'on-foot') { return "bind: the build hopped her on tied='$($read.tied)': with no Lifestone Tie she has no recall home" }
    $saved = @{}
    foreach ($row in $Rows) {
        $parts = @("$row".Trim() -split '\s+')
        if ($parts.Count -ge 2 -and $parts[0] -match '^\d+$') { $saved[[int]$parts[0]] = '0x' + $parts[1].PadLeft(8, '0').Substring(0, 4).ToUpperInvariant() }
    }
    $needs = @(@{ Type = 4; Name = 'Sanctuary' })
    if ($read.tied -eq 'yes') { $needs += @{ Type = 15; Name = 'LinkedLifestone' } }
    foreach ($need in $needs) {
        if (-not $saved.ContainsKey($need.Type)) { return "bind: the shard holds no $($need.Name) (position type $($need.Type)) for her after the build's log off" }
        if ($saved[$need.Type] -ne $read.bound_at) { return "bind: her saved $($need.Name) (position type $($need.Type)) is in landblock $($saved[$need.Type]), not $($read.bound_at) where the build bound her" }
    }
    return ''
}

function Get-DoraCommands {
    <#
      The run's command lines as argument arrays: Build is dotnet's (the headless host's --scenario=dora-build, given -CharacterFile as --dora-file, and -Account as --account and -CharacterName as --dora-character when a load makes a character other than Dora on her account; with -Hop and -GroundsDir it is given the folder as --dora-grounds-dir), Game is pwsh's (tools\play.ps1), Order is the line tools\order.ps1 gives her desk.
      The game's window, view and HUD are Qwinnie's watched run's (tools\lib\Climb.psm1, Get-ClimbCommands with -SteerRun): 1920x1080, the level up job, the steer desk open for looking and for
      command orders. Hers differ only in her own account, name, desk folder and user data, and no buff bot (with -CharacterFile and -KeepSourceBuffBot, the buff bot as her file's source has it).
      -LandGraph is passed to the game as --autopilot-land-graph: a generated ground whose walks were proved on the land graph is refused by a game without it (GeneratedGrounds.LandGraphRefusal).
      -File is her settings file as Read-AutopilotSettingsFile read it (tools\lib\AutopilotSettings.psm1), or $null: a [Settings] key it holds decides, so the option is not passed (pick), unless her launcher's
      switch was given (-Rating), which is passed and noted. Her window and UI scale are its [Display] values for -System, unless -FullScreen, -Resolution or -UiScale is given. Her loot stays on and the buff bot off
      whatever the file says: she fights and loots as a player with no buff bot, her build's rule (CLAUDE.md, Accounts); with -CharacterFile and -KeepSourceBuffBot her copied settings file's buff_bot decides, as her source's does (the owner, 2026-12-10). Notes holds each override. -AllowStaleBuild passes tools\play.ps1 -AllowStaleBuild
      (docs/development.md, "The build stamp"). -LeaveByRecall passes --leave-by-recall=on (docs/session.md section 217.4, "Leaving by recall"). -OutfitScore, -OutfitSearch and -GearKeep pass --outfit-score, --outfit-search and --gear-keep (report or on;
      not passed: the game's own default, on), each needing the one before (the gear's outfit work, docs/rating.md section 12). -GameOption entries are appended last, as given, each noted; Get-GameOptionRefusal (tools\lib\GameOption.psm1) checks
      them first. Own maps each option the launcher sets itself to the switch that sets it ('' for her build's rules).
    #>
    param(
        [int] $Level, [string] $Build = '', [string] $CharacterFile = '', [switch] $KeepSourceBuffBot, [string] $Account = 'dora', [string] $CharacterName = 'Dora', [switch] $Fresh, [string] $Hunt = '', [string] $Walk = '', [string] $QuestWalk = '', [string] $Order = '', [switch] $Hop,
        [int] $HuntMinutes = 30, [int] $TimeoutSeconds = 3600, [string] $SessionsDir = 'cache/dora/sessions',
        [string] $Rating = '', [string] $GroundsDir = '', [string] $LandGraph = '', [switch] $FullScreen, [string] $Resolution = '', [int] $UiScale = 0, $File = $null, [string] $System = 'pc', [string] $Settings = '', [string] $SettingsFile = '', [switch] $AllowStaleBuild, [switch] $LeaveByRecall,
        [string] $OutfitScore = '', [string] $OutfitSearch = '', [string] $GearKeep = '', [string[]] $GameOption = @())
    $ground = if ($Hunt) { $Hunt } else { $Walk }
    $buildLine = @('run', '--disable-build-servers', '--no-build', '--project', 'src/Lifestone.Headless', '--', '--scenario=dora-build', "--account=$Account", "--dora-level=$Level", "--record-session=$SessionsDir")
    if ($Build) { $buildLine += "--dora-build=$Build" }
    # -CharacterFile: the character file tools\lib\CharacterFile.psm1 wrote (docs/character-file.md), or the run's copy of it: the new character is built as the file says. Another name than Dora's is passed by name.
    if ($CharacterFile) { $buildLine += "--dora-file=$CharacterFile" }
    if ($CharacterName -cne 'Dora') { $buildLine += "--dora-character=$CharacterName" }
    if ($Fresh) { $buildLine += '--fresh-character' }
    if ($Hop -and $ground) {
        $buildLine += "--dora-hop=$ground"
        # The build reads the hop's ground from the same folder the game hunts from (docs/session.md section 219, "-Hop").
        if ($GroundsDir) { $buildLine += "--dora-grounds-dir=$GroundsDir" }
    }

    # The headless host has no store for her settings file: -SettingsFile (its repository-relative path) is her build's --settings-file, whose plays_as, cheat_free and creation keys are her policy there.
    if ($SettingsFile) { $buildLine += "--settings-file=$SettingsFile" }

    $notes = @()
    $fileName = if ($File -and $File.Path) { Split-Path -Leaf $File.Path } else { '' }
    $gameArgs = '--autopilot-job=level-up --autopilot-start --max-fps=60 --mute'
    # Her loot is on whatever her file says, her build's rule. The game writes her first file with its own loot = off, so a file's loot never decides; the game logs the override too (AutopilotDisplay.Switches).
    $gameArgs += ' --fight-loot=on'
    if ((Test-AutopilotSettingDecides -File $File -Key 'loot') -and $File.Settings['loot'] -ne 'on') { $notes += "the loot: her build's rule (she loots as a player) overrides $fileName's loot = $($File.Settings['loot']) (--fight-loot=on is passed)" }
    $gameArgs += ' --autopilot-climber=Dora'
    if ($Settings) { $gameArgs += " --settings=$Settings" }
    $gameArgs += ' --autopilot-steer-dir=cache/avatar/dora --autopilot-steer-observe --autopilot-stop-file=cache/avatar/dora/stop --autopilot-steer-orders'
    # No buff bot: her buffs are her own (docs/session.md section 219), her build's rule, so this stays whatever her file says; a copy asks the bot as its source does, so its copied file decides (the owner, 2026-12-10).
    # The ladder's quests and the villa are not hers either; a quest walk selects its one quest so the order is not refused by the run's selection. Her gates are her file's gates (check or ignore).
    if (-not ($CharacterFile -and $KeepSourceBuffBot)) { $gameArgs += ' --autopilot-buff-bot=off' }
    $gameArgs += ' --autopilot-villa=off'
    if (-not ($CharacterFile -and $KeepSourceBuffBot) -and (Test-AutopilotSettingDecides -File $File -Key 'buff_bot') -and $File.Settings['buff_bot'] -ne 'off') { $notes += "the buff bot: her build's rule (no buff bot) overrides $fileName's buff_bot = $($File.Settings['buff_bot']) (--autopilot-buff-bot=off is passed)" }
    $gameArgs += if ($QuestWalk) { " --autopilot-ladder-quests=$QuestWalk" } else { ' --autopilot-ladder-quests=off' }
    # The rating in play (docs/rating.md, "In play"): her file's pick, or -Rating over it. With on she switches ground by herself, onto a ground that is auto in her settings file. She may share Qwinnie's ground (the owner, 2026-12-02).
    if ($Rating) {
        $gameArgs += " --rating-in-play=$Rating"
        if (Test-AutopilotSettingDecides -File $File -Key 'pick') { $notes += "-Rating $Rating overrides $fileName's pick = $($File.Settings['pick']) (--rating-in-play is passed)" }
    }
    if ($GroundsDir) { $gameArgs += " --autopilot-grounds-dir=$GroundsDir" }
    if ($LandGraph) { $gameArgs += " --autopilot-land-graph=$LandGraph" }
    if ($LeaveByRecall) { $gameArgs += ' --leave-by-recall=on' }
    if ($OutfitScore) { $gameArgs += " --outfit-score=$OutfitScore" }
    if ($OutfitSearch) { $gameArgs += " --outfit-search=$OutfitSearch" }
    if ($GearKeep) { $gameArgs += " --gear-keep=$GearKeep" }
    # The window and the UI scale: her file's [Display] for the system, else 1920x1080 as Qwinnie's; -FullScreen, -Resolution and -UiScale win.
    $display = Get-AutopilotDisplayPlan -File $File -System $System -Resolution $Resolution -FullScreen:$FullScreen -UiScale $UiScale -DefaultWindow @('-Resolution', '1920x1080')
    $size = @($display.Window | Where-Object { $_ })
    $notes += @($display.Notes)
    if ($null -ne $display.UiScale) { $gameArgs += " --ui-scale=$($display.UiScale)" }
    # The options the launcher sets itself: each a switch passes, given or not, then every other one on this line.
    $own = [ordered]@{}
    foreach ($switch in $script:DoraSwitchOptions.Keys) { $own[$script:DoraSwitchOptions[$switch]] = $switch }
    foreach ($m in [regex]::Matches($gameArgs, '(?<=^|\s)--[a-z0-9-]+')) { if (-not $own.Contains($m.Value)) { $own[$m.Value] = '' } }
    foreach ($option in $GameOption) {
        $gameArgs += " $option"
        $notes += "-GameOption ${option}: passed to the game as given"
    }
    $gameLine = @('-NoProfile', '-File', 'tools/play.ps1', '-Account', $Account, '-Character', $CharacterName, '-Offscreen', '-OnScreen', '-IsolateUserData', '-UserDataSlot', 'dora', '-KeepServer', '-NoBuild') + @(if ($AllowStaleBuild) { '-AllowStaleBuild' }) + @('-TimeoutSeconds', "$TimeoutSeconds") + $size + @("-GameArgs:$gameArgs")

    $line = ''
    if ($Hunt) { $line = "hunt $Hunt minutes $HuntMinutes" }
    # TODO(dora-walk-route): the desk has no order that only walks a route (/walk is a stub, /go runs only inside a group): a walk is the way in to the ground, ended by her first kill there.
    elseif ($Walk) { $line = "hunt $Walk kills 1" }
    elseif ($QuestWalk) { $line = "quest $QuestWalk" }
    elseif ($Order) { $line = $Order }
    return @{ Build = $buildLine; Game = $gameLine; OrderLine = $line; Ground = $ground; Notes = @($notes); Own = $own }
}

# The game option each switch of Get-DoraCommands passes. -GameOption may not name one even when its switch is not given.
$script:DoraSwitchOptions = [ordered]@{
    '-Settings' = '--settings'; '-QuestWalk' = '--autopilot-ladder-quests'; '-Rating' = '--rating-in-play'; '-GroundsDir' = '--autopilot-grounds-dir'; '-LandGraph' = '--autopilot-land-graph'
    '-LeaveByRecall' = '--leave-by-recall'; '-OutfitScore' = '--outfit-score'; '-OutfitSearch' = '--outfit-search'; '-GearKeep' = '--gear-keep'; '-UiScale' = '--ui-scale'
}

function Get-DoraPreferencesPath {
    <#
      Her UserPreferences.ini: the game's user data in her slot of tools\godot.ps1 -IsolateUserData -UserDataSlot dora. Windows keeps it under the slot's APPDATA, macOS under the slot's HOME
      (Library/Application Support), Linux under the slot's HOME (.local/share).
    #>
    param([string] $RepoRoot, [string] $Platform = '')
    $slot = Join-Path (Join-Path (Join-Path $RepoRoot 'cache') 'godot') 'slot-dora'
    $os = if ($Platform) { $Platform } elseif ($IsWindows) { 'windows' } elseif ($IsMacOS) { 'macos' } else { 'linux' }
    $base = switch ($os) {
        'windows' { Join-Path (Join-Path $slot 'roaming') 'Godot' }
        'macos' { [IO.Path]::Combine($slot, 'home', 'Library', 'Application Support', 'Godot') }
        default { [IO.Path]::Combine($slot, 'home', '.local', 'share', 'godot') }
    }
    return [IO.Path]::Combine($base, 'app_userdata', 'Lifestone', 'UserPreferences.ini')
}

function Get-DoraGraphics {
    <#
      The [Render] values of a graphics level, by the retail names the game's preference table reads (src/Lifestone.Client/Preferences/PreferenceTable.cs): high is the top texture detail,
      anisotropic filtering and the VeryHigh draw distance (15 landblock rings). The same four the game sets at its start for a settings file's graphics = high (AutopilotDisplay.HighGraphics); -Graphics high
      writes them before the start, an override of a file that says default.
    #>
    param([ValidateSet('high')] [string] $Level)
    return [ordered]@{ LandscapeTextureDetail = 'VeryHigh'; EnvironmentTextureDetail = 'VeryHigh'; TextureFiltering = 'Anisotropic'; LandscapeDrawDistance = 'VeryHigh' }
}

function Set-DoraPreferences {
    <#
      Sets keys of one section of an INI text (UserPreferences.ini), keeping every other line as it is: a key there is replaced, a missing key is added at the section's end, a missing section is
      added at the file's end. Returns the new text.
    #>
    param([string] $Text, [string] $Section, [System.Collections.IDictionary] $Values)
    $lines = [System.Collections.Generic.List[string]]::new()
    if ($Text) { foreach ($l in ($Text -split "`r?`n")) { $lines.Add($l) } }
    while ($lines.Count -gt 0 -and $lines[$lines.Count - 1] -eq '') { $lines.RemoveAt($lines.Count - 1) }
    $start = $lines.IndexOf("[$Section]")
    if ($start -lt 0) {
        if ($lines.Count -gt 0) { $lines.Add('') }
        $lines.Add("[$Section]")
        $start = $lines.Count - 1
    }
    $end = $start + 1
    while ($end -lt $lines.Count -and $lines[$end] -notmatch '^\[') { $end++ }
    $insert = $end
    while ($insert -gt $start + 1 -and $lines[$insert - 1] -eq '') { $insert-- }
    foreach ($key in $Values.Keys) {
        $found = $false
        for ($i = $start + 1; $i -lt $insert; $i++) {
            if ($lines[$i] -match "^\s*$([regex]::Escape($key))\s*=") { $lines[$i] = "$key=$($Values[$key])"; $found = $true; break }
        }
        if (-not $found) { $lines.Insert($insert, "$key=$($Values[$key])"); $insert++ }
    }
    return ($lines -join "`n") + "`n"
}

function Get-DoraPlayKeys {
    <#
      Who she is, as her settings file says it: the [Settings] keys of her template (tools\templates\Autopilot-Dora.ini, which AutopilotSettingsFile.FirstTestClimberText writes) that make her policy
      (CharacterPolicy.Of): plays_as, cheat_free, banks_with_buff_bot, endurance_for_coordination and look. Returns them as an ordered table, key to word.
    #>
    param([string] $Template)
    $read = Read-AutopilotSettingsFile -Path $Template
    if (-not $read.Found) { throw "her settings template is missing: $Template" }
    $keys = [ordered]@{}
    foreach ($key in 'plays_as', 'cheat_free', 'banks_with_buff_bot', 'endurance_for_coordination', 'look') {
        if (-not $read.Settings.ContainsKey($key)) { throw "her settings template holds no $key line: $Template" }
        $keys[$key] = $read.Settings[$key]
    }
    return $keys
}

function Get-DoraCopyPlayKeys {
    <#
      The play keys (Get-DoraPlayKeys) of a loaded character's settings file: the source's own words, from its settings file (-SourceFile, as Read-AutopilotSettingsFile read it, or $null), else the kind its character file names
      (-PlaysAs, the file's source.playsAs), else her template's. cheat_free and banks_with_buff_bot are hers whatever the source's file says: the server mod's verbs that build her are refused to a cheat-free character
      (ClimberRefusal in PlayerTools.cs), and a copy never banks with the buff bot. Returns @{ Keys; Lines }, a line a key with whose word it is.
    #>
    param([Parameter(Mandatory)] [string] $Template, $SourceFile = $null, [string] $PlaysAs = '', [string] $Source = 'the source')
    $keys = Get-DoraPlayKeys -Template $Template
    $lines = [System.Collections.Generic.List[string]]::new()
    foreach ($key in @($keys.Keys)) {
        $hers = @{ cheat_free = 'the server mod builds no cheat-free character'; banks_with_buff_bot = 'a copy never banks with the buff bot' }[$key]
        if ($hers) { $lines.Add("[Settings] $key = $($keys[$key]) (hers, not ${Source}'s: $hers)"); continue }
        $own = if ($SourceFile -and $SourceFile.Found -and $SourceFile.Settings.ContainsKey($key)) { [string]$SourceFile.Settings[$key] } else { '' }
        $whose = "as ${Source}'s settings file has it"
        if ($key -eq 'plays_as' -and $own -in '', 'other') { $own = $PlaysAs; $whose = "as ${Source}'s character file has it" } # other: a character with no ladder, which the level up job does not play
        if ($own -and $own -ne 'other') { $keys[$key] = $own; $lines.Add("[Settings] $key = $own ($whose)") }
        else { $lines.Add("[Settings] $key = $($keys[$key]) (her template's: $Source names none)") }
    }
    return @{ Keys = $keys; Lines = @($lines) }
}

function Get-DoraSourceKind {
    <#
      The kind a character's own Autopilot-<name>.ini in -Folder names (plays_as), or '' when it has no file, no such line or the word other, which is no ladder's kind. A save writes it into the character file (source.playsAs),
      so the file still says it where that settings file is not.
    #>
    param([Parameter(Mandatory)] [string] $Name, [Parameter(Mandatory)] [string] $Folder)
    $word = [string](Read-AutopilotSettingsFile -Path (Join-Path $Folder "Autopilot-$Name.ini")).Settings['plays_as']
    return $(if ($word -eq 'other') { '' } else { $word })
}

function New-DoraCopySettings {
    <#
      The settings file of a character file's character, for the load (tools\dora.ps1) and for a growth of the file (tools\character-file.ps1 grow): the source's own Autopilot-<name>.ini in -Folder, or her template with no
      buff bot when it has none, through New-CharacterFileSettings (tools\lib\CharacterFile.psm1), with the play keys of Get-DoraCopyPlayKeys. Returns that table with Found and Path, the source's file.
    #>
    param([Parameter(Mandatory)] $File, [Parameter(Mandatory)] [string] $Folder, [Parameter(Mandatory)] [string] $Template)
    $name = [string]$File['source']['name']
    $path = Join-Path $Folder "Autopilot-$name.ini"
    $own = Read-AutopilotSettingsFile -Path $path
    $text = Get-Content -LiteralPath $(if ($own.Found) { $path } else { $Template }) -Raw
    if (-not $own.Found) { $text = Set-DoraPreferences -Text $text -Section 'Settings' -Values ([ordered]@{ buff_bot = 'off' }) }
    $made = New-CharacterFileSettings -Text $text -Source $(if ($own.Found) { $name } else { 'her template' })
    $play = Get-DoraCopyPlayKeys -Template $Template -SourceFile $own -PlaysAs ([string]$File['source']['playsAs']) -Source $name
    $made.Text = Set-DoraPreferences -Text $made.Text -Section 'Settings' -Values $play.Keys
    $made.Changes = @($made.Changes) + @($play.Lines)
    $made.Found = $own.Found
    $made.Path = $path
    return $made
}

function Set-DoraPlayKeys {
    <#
      Her settings file with her play keys (Get-DoraPlayKeys) in it, checked after it is written: a file she has is kept as it is but for those keys, set where they differ and added where they are missing; with none, her template is
      copied (the first file of the live test character). The game plays her by this file (the level up job stops by name when its plays_as names no ladder's kind), so her launcher puts them there before the game starts. A file that
      names another ladder's kind than her template's keeps that kind and its own creation words, endurance_for_coordination and look: a swordsman has the Coordination a mage gives up. Only cheat_free and banks_with_buff_bot are
      hers there. -PlanOnly writes nothing.
      Returns @{ Lines } with a line for the change or for what stands.
    #>
    param([string] $Path, [string] $Template, [switch] $PlanOnly)
    $keys = Get-DoraPlayKeys -Template $Template
    $lines = [System.Collections.Generic.List[string]]::new()
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
        $lines.Add($(if ($PlanOnly) { "play keys: would write $Path from $Template (her first file)" } else { "play keys: written: $Path from $Template (her first file)" }))
        if (-not $PlanOnly) {
            New-Item -ItemType Directory -Force -Path (Split-Path -Parent $Path) | Out-Null
            Copy-Item -LiteralPath $Template -Destination $Path
        }
    }
    else {
        $had = (Read-AutopilotSettingsFile -Path $Path).Settings
        if ($had.ContainsKey('plays_as') -and $had['plays_as'] -notin 'other', $keys['plays_as']) {
            $keys['plays_as'] = $had['plays_as']
            foreach ($key in 'endurance_for_coordination', 'look') { $keys.Remove($key) }
        }
        $changed = @($keys.Keys | Where-Object { -not $had.ContainsKey($_) -or $had[$_] -ne $keys[$_] })
        if ($changed.Count -eq 0) { $lines.Add('play keys: stand: ' + (($keys.Keys | ForEach-Object { "$_ = $($keys[$_])" }) -join ', ')) }
        else {
            foreach ($key in $changed) { $lines.Add("play keys: $key = $(if ($had.ContainsKey($key)) { $had[$key] } else { 'none' }) -> $($keys[$key])$(if ($PlanOnly) { ' (would be set)' })") }
            if (-not $PlanOnly) { Set-Content -LiteralPath $Path -Value (Set-DoraPreferences -Text (Get-Content -LiteralPath $Path -Raw) -Section 'Settings' -Values $keys) -NoNewline -Encoding utf8NoBOM }
        }
    }
    if (-not $PlanOnly) {
        $now = (Read-AutopilotSettingsFile -Path $Path).Settings
        $off = @($keys.Keys | Where-Object { -not $now.ContainsKey($_) -or $now[$_] -ne $keys[$_] })
        if ($off.Count -gt 0) { throw "her settings file $Path does not read back $($off -join ', ') as her template has them" }
    }
    return @{ Lines = @($lines) }
}

Import-Module (Join-Path $PSScriptRoot 'AutopilotSettings.psm1') -DisableNameChecking

Export-ModuleMember -Function Get-DoraPlayKeys, Get-DoraCopyPlayKeys, Get-DoraSourceKind, New-DoraCopySettings, Set-DoraPlayKeys, Get-DoraPreferencesPath, Get-DoraGraphics, Set-DoraPreferences, Get-DoraStatus, Get-DoraField, Test-DoraStatusLive, Get-DoraGround, Get-DoraBindVerdict, Get-DoraCommands

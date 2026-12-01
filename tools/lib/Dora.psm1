# tools\dora.ps1's pure parts (docs/session.md section 219): the command lines, and the two rules that keep Dora off Qwinnie's ground. Nothing here starts a process or reads the backend.

Set-StrictMode -Version Latest

# A landblock's side in metres: 8 cells of 24 m (the dats' landblock grid). It is the default reach of the keep-away rule, a launcher choice and not a game fact: see Get-DoraKeepAwayVerdict.
$script:LandblockMetres = 192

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

function Get-DoraLandblock {
    <# The picture's landblock as a number (place.landblock, '0x5948'), or -1. #>
    param($Status)
    $text = [string](Get-DoraField $Status 'place.landblock')
    if ($text -notmatch '^0x(?<h>[0-9A-Fa-f]{1,4})$') { return -1 }
    return [Convert]::ToInt32($Matches['h'], 16)
}

function Get-DoraGround {
    <#
      A ground by its key, for the launcher's checks: Found, Generated, Landblocks (numbers) and Refusal ('' when a run may hunt it). A hand profile (-ProfilesDir\<key>.json) wins, as in the game
      (docs/session.md section 217.6). Else the key is looked up in -GroundsDir, the folder --autopilot-grounds-dir names: <key>\<key>.json with its <key>.proof.json. A generated ground is refused
      by name when its proof is absent, is for another text or names a refusal: the game takes no such ground (GeneratedGrounds.Check), so the hunt order would be refused in the world.
      The land graph's version is the game's own check (GeneratedGrounds.LandGraphRefusal) and is not read here.
    #>
    param([string] $Key, [string] $ProfilesDir, [string] $GroundsDir = '')
    $ground = @{ Found = $false; Generated = $false; Landblocks = @(); Refusal = '' }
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
    return $ground
}

function Get-DoraGroundRefusal {
    <#
      Before launch: why Dora may not be sent to -Ground, or '' when she may. Refused when Qwinnie's live picture puts her there: she stands on that ground (place.ground_key), it is her rung's
      ground (rung.ground: where her job takes her next), she stands in one of the ground's own landblocks (-Landblocks, the profile's), or one of those two grounds of hers shares a landblock
      with it under another key (-QwinnieGrounds: her grounds' keys and their landblocks; a generated ground and a hand profile of one dungeon have two keys). A picture that is absent or not
      live refuses nothing.
    #>
    param($Qwinnie, [string] $Ground, [int[]] $Landblocks = @(), [hashtable] $QwinnieGrounds = @{}, [datetime] $Now = [datetime]::UtcNow)
    if (-not (Test-DoraStatusLive $Qwinnie $Now)) { return '' }
    $name = [string](Get-DoraField $Qwinnie 'character.name')
    if ($Ground -and (Get-DoraField $Qwinnie 'place.ground_key') -eq $Ground) { return "$name stands on the ground '$Ground' (her status.json, place.ground_key)" }
    if ($Ground -and (Get-DoraField $Qwinnie 'rung.ground') -eq $Ground) { return "'$Ground' is the ground of $name's rung (her status.json, rung.ground)" }
    $block = Get-DoraLandblock $Qwinnie
    if ($block -ge 0 -and $Landblocks -contains $block) { return ("$name stands in landblock 0x{0:X4}, one of the ground's own (her status.json, place.landblock)" -f $block) }
    foreach ($field in @('place.ground_key', 'rung.ground')) {
        $hers = [string](Get-DoraField $Qwinnie $field)
        if (-not $hers -or -not $QwinnieGrounds.ContainsKey($hers)) { continue }
        $shared = @($QwinnieGrounds[$hers] | Where-Object { $Landblocks -contains $_ })
        if ($shared.Count -gt 0) { return ("'$Ground' shares landblock 0x{0:X4} with '$hers', $name's ground (her status.json, $field)" -f $shared[0]) }
    }
    return ''
}

function Get-DoraKeepAwayVerdict {
    <#
      During the run: why Dora must stop, or '' while she may go on. She stops when both pictures are live and Qwinnie is within reach of her: in the same landblock (a dungeon is one landblock,
      and indoor positions of two landblocks do not compare), or, both outdoors, within -ReachMetres on the land (each landblock is 192 m a side; place.xyz is local to it). The default reach is one
      landblock's side, 192 m, against the 40 m her own picture reports as her attack reach (threat.attack_reach_m). It is the launcher's choice (-KeepAwayMetres), not a game fact.
    #>
    param($Qwinnie, $Dora, [double] $ReachMetres = $script:LandblockMetres, [datetime] $Now = [datetime]::UtcNow)
    if (-not (Test-DoraStatusLive $Qwinnie $Now) -or -not (Test-DoraStatusLive $Dora $Now)) { return '' }
    $q = Get-DoraLandblock $Qwinnie
    $d = Get-DoraLandblock $Dora
    if ($q -lt 0 -or $d -lt 0) { return '' }
    # The owner's ruling (M6 D146, ruling 10) keeps Dora off Qwinnie's ground and walk; the two share a home town, so either one at home
    # (place.class 'home' in her status.json) is no reason to stop.
    if ([string](Get-DoraField $Qwinnie 'place.class') -eq 'home' -or [string](Get-DoraField $Dora 'place.class') -eq 'home') { return '' }
    # Live 2026-11-30 21:10:22 UTC: both passed through the Town Network's hub (landblock 0x0007, place.class 'elsewhere', indoors). A shared indoor
    # transit point is neither one's ground nor an overland walk: with neither on a ground (place.class 'ground'), indoors is no reason to stop.
    $onGround = [string](Get-DoraField $Qwinnie 'place.class') -eq 'ground' -or [string](Get-DoraField $Dora 'place.class') -eq 'ground'
    if (-not $onGround -and ((Get-DoraField $Qwinnie 'place.indoors') -or (Get-DoraField $Dora 'place.indoors'))) { return '' }
    $name = [string](Get-DoraField $Qwinnie 'character.name')
    if ($q -eq $d) { return ("keep-away: $name is in Dora's landblock 0x{0:X4}" -f $d) }
    if ((Get-DoraField $Qwinnie 'place.indoors') -or (Get-DoraField $Dora 'place.indoors')) { return '' }
    $qp = @(Get-DoraField $Qwinnie 'place.xyz')
    $dp = @(Get-DoraField $Dora 'place.xyz')
    if ($qp.Count -lt 2 -or $dp.Count -lt 2) { return '' }
    $dx = ((($q -shr 8) - ($d -shr 8)) * $script:LandblockMetres) + ([double]$qp[0] - [double]$dp[0])
    $dy = ((($q -band 0xFF) - ($d -band 0xFF)) * $script:LandblockMetres) + ([double]$qp[1] - [double]$dp[1])
    $metres = [Math]::Sqrt(($dx * $dx) + ($dy * $dy))
    if ($metres -le $ReachMetres) { return ("keep-away: $name is {0:0} m from Dora on the land, inside the reach of {1:0} m" -f $metres, $ReachMetres) }
    return ''
}

function Get-DoraBindVerdict {
    <#
      After the build's log off: why her bind is not saved in the shard, or '' when it is. -Verdict is the build's verdict line (bound=, tied=, bound_at=<the landblock she bound in>); -Rows are the
      character's saved lifestone rows, each '<position type> <cell, hex>' (ace_shard.biota_properties_position). ACE's Sanctuary is position type 4 (a lifestone's use; where a death sends her) and
      its LinkedLifestone is 15 (Lifestone Tie; what Lifestone Recall reads): ACE.Entity/Enum/Properties/PositionType.cs, WorldObject_Magic.cs 972 and 1089. bound=yes needs row 4 in that landblock;
      tied=yes needs row 15 there too; with -Hop the tie is needed, since the recall home is her one way back from inside a ground.
    #>
    param([string] $Verdict, [string[]] $Rows = @(), [switch] $Hop)
    $read = @{}
    foreach ($name in 'bound', 'tied', 'bound_at') { $read[$name] = if ($Verdict -match "(?:^|\s)$name=(\S+)") { $Matches[1] } else { '' } }
    if ($read.bound -ne 'yes') { return "bind: the build's verdict does not say bound=yes (bound='$($read.bound)')" }
    if ($Hop -and $read.tied -ne 'yes') { return "bind: the build hopped her on tied='$($read.tied)': with no Lifestone Tie she has no recall home" }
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
      The run's command lines as argument arrays: Build is dotnet's (the headless host's --scenario=dora-build; with -Hop and -GroundsDir it is given the folder as --dora-grounds-dir), Game is pwsh's (tools\play.ps1), Order is the line tools\order.ps1 gives her desk.
      The game's window, view and HUD are Qwinnie's watched run's (tools\lib\Climb.psm1, Get-ClimbCommands with -SteerRun): 1920x1080, the level up job, the steer desk open for looking and for
      command orders. Hers differ only in her own account, name, desk folder and user data, and no buff bot.
    #>
    param(
        [int] $Level, [string] $Build = '', [switch] $Fresh, [string] $Hunt = '', [string] $Walk = '', [string] $QuestWalk = '', [string] $Order = '', [switch] $Hop,
        [int] $HuntMinutes = 30, [int] $TimeoutSeconds = 3600, [string] $SessionsDir = 'cache/dora/sessions',
        [string] $Rating = '', [string[]] $PickNever = @(), [string] $GroundsDir = '', [switch] $FullScreen)
    $ground = if ($Hunt) { $Hunt } else { $Walk }
    $buildLine = @('run', '--disable-build-servers', '--no-build', '--project', 'src/Lifestone.Headless', '--', '--scenario=dora-build', '--account=dora', "--dora-level=$Level", "--record-session=$SessionsDir")
    if ($Build) { $buildLine += "--dora-build=$Build" }
    if ($Fresh) { $buildLine += '--fresh-character' }
    if ($Hop -and $ground) {
        $buildLine += "--dora-hop=$ground"
        # The build reads the hop's ground from the same folder the game hunts from (docs/session.md section 219, "-Hop").
        if ($GroundsDir) { $buildLine += "--dora-grounds-dir=$GroundsDir" }
    }

    $gameArgs = '--autopilot-job=level-up --autopilot-start --max-fps=60 --mute --fight-loot=on --autopilot-climber=Dora'
    $gameArgs += ' --autopilot-steer-dir=cache/avatar/dora --autopilot-steer-observe --autopilot-stop-file=cache/avatar/dora/stop --autopilot-steer-orders'
    # No buff bot: her buffs are her own (docs/session.md section 219). The ladder's quests and the villa are not hers either; a quest walk selects its one quest so the order is not refused by the run's selection.
    $gameArgs += ' --autopilot-buff-bot=off --autopilot-villa=off'
    # As Qwinnie's sprint runs (tools\climb.ps1 -RungHoldsReport): the rungs' gates are read and logged and do not hold her, so her level's own rung is hers and a hunt order is not held behind a gate.
    $gameArgs += ' --autopilot-rung-holds=report'
    $gameArgs += if ($QuestWalk) { " --autopilot-ladder-quests=$QuestWalk" } else { ' --autopilot-ladder-quests=off' }
    # The rating in play (docs/rating.md, "In play"): with on she switches ground by herself, never onto a ground named here (Qwinnie's).
    if ($Rating) { $gameArgs += " --rating-in-play=$Rating" }
    $never = @($PickNever | Where-Object { $_ -match '^[a-z0-9]+(-[a-z0-9]+)*$' } | Sort-Object -Unique)
    # The owner's ruling (M6 D146, ruling 10): Dora is never on Qwinnie's ground: her own ladder holds those grounds for the session too.
    if ($never.Count -gt 0) { $gameArgs += " --rating-pick-never=$($never -join ',') --autopilot-hold-grounds=$($never -join ',')" }
    if ($GroundsDir) { $gameArgs += " --autopilot-grounds-dir=$GroundsDir" }
    # The window: 1920x1080 as Qwinnie's, or with -FullScreen the whole screen at its own resolution.
    $size = if ($FullScreen) { @('-FullScreen') } else { @('-Resolution', '1920x1080') }
    $gameLine = @('-NoProfile', '-File', 'tools/play.ps1', '-Account', 'dora', '-Character', 'Dora', '-Offscreen', '-OnScreen', '-IsolateUserData', '-UserDataSlot', 'dora', '-KeepServer', '-NoBuild', '-TimeoutSeconds', "$TimeoutSeconds") + $size + @("-GameArgs:$gameArgs")

    $line = ''
    if ($Hunt) { $line = "hunt $Hunt minutes $HuntMinutes" }
    # TODO(dora-walk-route): the desk has no order that only walks a route (/walk is a stub, /go runs only inside a group): a walk is the way in to the ground, ended by her first kill there.
    elseif ($Walk) { $line = "hunt $Walk kills 1" }
    elseif ($QuestWalk) { $line = "quest $QuestWalk" }
    elseif ($Order) { $line = $Order }
    return @{ Build = $buildLine; Game = $gameLine; OrderLine = $line; Ground = $ground }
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
      anisotropic filtering and the VeryHigh draw distance (15 landblock rings).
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

Export-ModuleMember -Function Get-DoraPreferencesPath, Get-DoraGraphics, Set-DoraPreferences, Get-DoraStatus, Get-DoraField, Test-DoraStatusLive, Get-DoraLandblock, Get-DoraGround, Get-DoraGroundRefusal, Get-DoraKeepAwayVerdict, Get-DoraBindVerdict, Get-DoraCommands

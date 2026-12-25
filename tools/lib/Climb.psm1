# tools\climb.ps1's pure parts (M6 item 0 F5, review 0-R3): the verdict lines of the climb's three steps read from their logs, the rule that lets the third step start, and the summed verdict line.
# Nothing here starts a process, reads a setting or touches the backend; tools\climb.ps1 does that and tests call these directly.

Set-StrictMode -Version Latest

# The climbers tools\climb.ps1 starts, a row each, the game's default (--autopilot-climber) first. The game's own table is JourneyPlans.Climbers (src\Lifestone.Client); a test holds the two equal.
#   Account, Journey    the account the character lives on, and its first journey (--journey)
#   Whose               the word for what is the character's, in this launcher's lines
#   PlaysAs             the word its settings file must say (plays_as): which kind of climber it is
#   FileDecides         its settings file decides the run's switches, its quests and its window; else the launcher's switches do
#   Desk, DeskOrders    the steer desk of a run that names none (-SteerRun), '' for no desk; and whether that desk takes orders
#   SharedDesk          a desk and the stats record stand in the main checkout, where another worktree's run and a page already open find them. The MCP there reads the desk written last, so this is one climber's only
#   Wren                Wren the Blurry is started beside it
#   OnScreen            a watched run's window stands on the desktop, not far off it
#   KeepsLiving         a start never deletes a living character
$script:Climbers = @(
    [pscustomobject]@{ Name = 'Winnie'; Account = 'test'; Journey = 'climber'; Whose = 'her'; PlaysAs = 'climber'; FileDecides = $false; Desk = ''; DeskOrders = $false; SharedDesk = $false; Wren = $false; OnScreen = $false; KeepsLiving = $false }
    [pscustomobject]@{ Name = 'Qwinnie'; Account = 'qwinnie'; Journey = 'qwinnie'; Whose = 'her'; PlaysAs = 'climber'; FileDecides = $true; Desk = 'qwinnie'; DeskOrders = $false; SharedDesk = $true; Wren = $true; OnScreen = $true; KeepsLiving = $false }
    [pscustomobject]@{ Name = 'Hazzard'; Account = 'hazzard'; Journey = 'hazzard'; Whose = 'his'; PlaysAs = 'fighter'; FileDecides = $true; Desk = 'hazzard'; DeskOrders = $true; SharedDesk = $false; Wren = $false; OnScreen = $false; KeepsLiving = $true }
)

# The Atlan weapon each kind of climber's ladder makes, by its plays_as word: the word of that finish goal (FinishRule.WeaponOf, src\Lifestone.Client; a test holds the two equal).
$script:FinishWeapons = @{ climber = 'wand'; fighter = 'sword' }

function Get-ClimbClimber {
    <# The row of the climber named, in any case. Another name is refused, so no run is ever made of one climber's account and another's name. With no -Name, every row. #>
    param([string] $Name)
    if (-not $PSBoundParameters.ContainsKey('Name')) { return $script:Climbers }
    $row = @($script:Climbers | Where-Object { $_.Name -eq $Name })
    if ($row.Count -ne 1) { throw "'$Name' is not a climber: the climbers are $($script:Climbers.Name -join ', ')" }
    return $row[0]
}

function Get-ClimbStartRefusal {
    <# Why the switches that say what a start does with the character cannot be given, or '' when they can. Whether one lives is the server's to say, so that refusal is the game's (ClimberStartRule, src\Lifestone.Client). #>
    param($Who, [switch] $SkipCreate, [switch] $Recreate, [switch] $Resume, [switch] $OneWindow)
    if ($Recreate -and -not $Who.KeepsLiving) { return "-Recreate is not needed for $($Who.Name): every start deletes the living $($Who.Name) and makes a new one" }
    if ($Resume -and -not $Who.KeepsLiving) { return "-Resume is not for $($Who.Name): every start deletes the living $($Who.Name) and makes a new one, and -SkipCreate goes on with the one that lives" }
    if (@($SkipCreate, $Recreate, $Resume | Where-Object { $_ }).Count -gt 1) { return "-SkipCreate goes on with the level up job, -Resume finishes a first journey that was cut short and -Recreate deletes $($Who.Name) and makes a new one: give one of them" }
    if ($Resume -and -not $OneWindow) { return '-Resume plays in the one window: give it with -OneWindow' }
    return ''
}

function Get-ClimbRoleRefusal {
    <#
      Why the settings file this launcher has read cannot play the climber, or '' when it can and when none was read. The game asks the same of the file it plays by (ClimberStartRule, AutopilotHostLogic.PolicyRefusal); asked here, nothing has
      been started and nothing has signed in to the account. By kind, as CharacterRole.Of: a file with no plays_as is a war mage's.
    #>
    param($Who, $File)
    if (-not $File) { return '' }
    $says = if ($File.Settings.ContainsKey('plays_as')) { $File.Settings['plays_as'] } else { '' }
    if (($says -eq 'fighter') -eq ($Who.PlaysAs -eq 'fighter')) { return '' }
    $own = "Autopilot-$($Who.Name).ini"
    $way = if ((Split-Path -Leaf $File.Path) -eq $own) { "Set that file aside, and a start writes it from tools/templates/$own, which says it" } else { "Without -Settings the start plays by $own" }
    return "$($Who.Name)'s settings file must say plays_as = $($Who.PlaysAs), and $($File.Path) $(if ($says) { "says plays_as = $says" } else { 'has no such line' }). $way"
}

function Get-ClimbFinishRefusal {
    <# Why the climber cannot have a goal it is asked to finish, by name, or '' when it can have them all: the weapon of another kind's ladder. Read from -Finish or, when that names none, from the settings file's finish line. #>
    param($Who, [string] $Finish = 'none', $File)
    $from, $asked = if ($Finish -ne 'none') { "-Finish $Finish", $Finish } elseif ($File -and $File.Settings.ContainsKey('finish')) { "finish = $($File.Settings['finish']) in $($File.Path)", $File.Settings['finish'] } else { '', 'none' }
    $own = $script:FinishWeapons[$Who.PlaysAs]
    foreach ($word in @($asked -split ',' | ForEach-Object { $_.Trim() })) {
        if ($word -ne $own -and $script:FinishWeapons.Values -contains $word) { return "$from`: the Atlan $word is not $($Who.Name)'s to finish: $($Who.Whose) ladder makes the Atlan $own, and the word for it is $own" }
    }
    return ''
}

function Lock-ClimbAccount {
    <#
      One start at a time on a climber's account, for as long as the lock returned here is open. A second sign-in to an account ends the session that has it (account_login_boots_in_use; ACE AuthenticationHandler.AccountSelectCallback), so a
      start beside a live run throws that run off the server, even a start the game then refuses at the character list. -Folder is in the backend's runtime, which every checkout shares. The system frees the lock when the process that holds it
      ends, however it ends. Only this launcher takes it: a game started by tools\play.ps1, or one that outlives a killed launcher, holds none.
      Returns @{ Lock; Refusal }: the open lock, or why there is none. -Run is one clause about this run, for the refusal of the next.
    #>
    param($Who, [string] $Folder, [string] $Run = '')
    [void][IO.Directory]::CreateDirectory($Folder)
    $note = Join-Path $Folder "$($Who.Account).run.txt" # beside the lock, which nobody else can read while it is held
    try { $lock = [IO.File]::Open((Join-Path $Folder "$($Who.Account).lock"), 'OpenOrCreate', 'ReadWrite', 'None') }
    catch [IO.IOException] {
        $by = if (Test-Path -LiteralPath $note) { "$(Get-Content -LiteralPath $note -Raw)".Trim() } else { '' }
        return @{ Lock = $null; Refusal = "a run of $($Who.Name) that this launcher started has not ended$(if ($by) { " ($by)" }). A second sign-in to the account $($Who.Account) would throw it off the server, so nothing was started" }
    }
    Set-Content -LiteralPath $note -Value $Run -Encoding utf8
    return @{ Lock = $lock; Refusal = '' }
}

function Test-ClimbFresh {
    <# Whether this start puts the template's settings file in place of the character's. A row that keeps its character needs -Recreate for it: a plain start is refused while the character lives, and must not have taken the file it plays by. #>
    param($Who, [switch] $SkipCreate, [switch] $Recreate)
    if ($Who.KeepsLiving) { return [bool]$Recreate }
    return -not $SkipCreate
}

function Get-ClimbKeptLine {
    <# For a climber whose row keeps it, one clause for the climb's log: where it lives and plays, and what this start does with a living one. '' for the others. #>
    param($Who, [string] $Desk = '', [switch] $NoOrders, [switch] $SkipCreate, [switch] $Recreate, [switch] $Resume)
    if (-not $Who.KeepsLiving) { return '' }
    $does = if ($SkipCreate) { "goes on with the living $($Who.Name); nobody is deleted or made, and $($Who.Whose) first journey is not played" }
    elseif ($Resume) { "enters the living $($Who.Name) and plays what is left of $($Who.Whose) first journey; nobody is deleted or made" }
    elseif ($Recreate) { "deletes the living $($Who.Name) and makes a new one" }
    else { "makes $($Who.Name). While one lives the game refuses it at the character list, before anybody is deleted or made: the ways on are -SkipCreate, -OneWindow -Resume and -Recreate" }
    return "$($Who.Name) on the account $($Who.Account), first journey $($Who.Journey), $(if ($Desk) { "desk cache/avatar/$Desk with orders $(if ($NoOrders) { 'off' } else { 'on' })" } else { 'no desk' }). This start $does"
}

function Get-ClimbStartFailure {
    <# The line in which the game's window or the headless host says why a start ended, '' when the log has none. A refusal names the ways on there. #>
    param([string] $Text)
    $window = Get-ClimbLine -Text $Text -Pattern 'climber start: done ok=false '
    if ($window) { return $window }
    return Get-ClimbFirstLine -Text $Text -Pattern 'ERROR (climber|headless): '
}

function Get-ClimbLine {
    <# The LAST line of $Text that holds $Pattern (log lines carry a time and a level before it), from the first match to the line's end; '' when there is none. #>
    param([string] $Text, [string] $Pattern)
    $found = [regex]::Matches([string]$Text, "(?m)$Pattern[^\r\n]*")
    if ($found.Count -eq 0) { return '' }
    return $found[$found.Count - 1].Value.TrimEnd()
}

function Get-ClimbFirstLine {
    param([string] $Text, [string] $Pattern)
    $m = [regex]::Match([string]$Text, "(?m)$Pattern[^\r\n]*")
    if ($m.Success) { return $m.Value.TrimEnd() }
    return ''
}

function ConvertFrom-ClimbFields {
    <# key=value tokens of a line as an ordered hashtable (the value runs to the next space). An absent key is simply absent: callers test with Contains, never assume. #>
    param([string] $Line)
    $fields = [ordered]@{}
    foreach ($m in [regex]::Matches([string]$Line, '(?<![\w.])(?<k>[A-Za-z_]\w*)=(?<v>\S*)')) { $fields[$m.Groups['k'].Value] = $m.Groups['v'].Value }
    return $fields
}

function Get-ClimbCount {
    <# An integer field, or $null when it is absent or not an integer (a count the log did not give is unread, never zero). #>
    param($Fields, [string] $Name)
    if ($Fields.Contains($Name) -and "$($Fields[$Name])" -match '^-?\d+$') { return [int]$Fields[$Name] }
    return $null
}

function Get-ClimbWord {
    param($Fields, [string] $Name)
    if ($Fields.Contains($Name)) { return [string]$Fields[$Name] }
    return $null
}

function Get-ClimbCreateVerdict {
    <#
      Step 1 (--scenario=climber-create): the headless summary line (ok=1) and the climber's verdict line. Returns @{ Ok; Granted; Level; Line; Why }.
      -OneWindow (M6 onscreen start, --login-check=climber-start): the window's one log instead: the run's own 'climber start: creation done ok=' line and the FIRST verdict line (the run logs one; the level up job that follows logs none).
      The process's exit code belongs to the whole run there, so it is not read for this part.
    #>
    param([string] $Text, [int] $ExitCode, [switch] $OneWindow)
    if ($OneWindow) {
        $done = Get-ClimbFirstLine -Text $Text -Pattern 'climber start: creation done ok='
        $line = Get-ClimbFirstLine -Text $Text -Pattern '(\[climber\]|climber:) verdict '
        $f = ConvertFrom-ClimbFields $line
        $why = @()
        if (-not $done) { $why += "no 'climber start: creation done' line" } elseif ($done -notmatch 'creation done ok=true\b') { $why += 'the creation done line is not ok=true' }
        if (-not $line) { $why += "no '[climber] verdict' line" }
        elseif ((Get-ClimbWord $f 'template') -ne 'ok') { $why += "template=$(Get-ClimbWord $f 'template')" }
        return @{ Ok = ($why.Count -eq 0); Granted = (Get-ClimbCount $f 'granted'); Level = (Get-ClimbCount $f 'level'); Line = $line; Why = ($why -join '; ') }
    }

    $done = Get-ClimbLine -Text $Text -Pattern 'headless done scenario=climber-create'
    $line = Get-ClimbLine -Text $Text -Pattern '(\[climber\]|climber:) verdict ' # the headless console writes 'climber: verdict', the loopback sink '[climber] verdict' (item 0 live probe 2)
    $f = ConvertFrom-ClimbFields $line
    $why = @()
    if ($ExitCode -ne 0) { $why += "exit code $ExitCode" }
    if (-not $done) { $why += "no 'headless done scenario=climber-create' line" } elseif ($done -notmatch '\bok=1\b') { $why += 'the headless line is not ok=1' }
    if (-not $line) { $why += "no '[climber] verdict' line" }
    elseif ((Get-ClimbWord $f 'template') -ne 'ok') { $why += "template=$(Get-ClimbWord $f 'template')" }
    return @{ Ok = ($why.Count -eq 0); Granted = (Get-ClimbCount $f 'granted'); Level = (Get-ClimbCount $f 'level'); Line = $line; Why = ($why -join '; ') }
}

function Get-ClimbJourneyVerdict {
    <#
      Step 2 (--scenario=journey --journey=climber): the journey's done line and the climber line. Returns @{ Ok; CheatFree; Granted; Place; RecoveryPlace; Level; Stop; Line; Why }.
      -OneWindow: the FIRST of each line in the window's one log (the start-up journey's come before anything the level up job logs), and no exit code (the whole run's).
    #>
    param([string] $Text, [int] $ExitCode, [switch] $OneWindow)
    if ($OneWindow) {
        $done = Get-ClimbFirstLine -Text $Text -Pattern 'journey done ok='
        $line = Get-ClimbFirstLine -Text $Text -Pattern 'journey climber cheat_free='
    }
    else {
        $done = Get-ClimbLine -Text $Text -Pattern 'journey done ok='
        $line = Get-ClimbLine -Text $Text -Pattern 'journey climber cheat_free='
    }
    $f = ConvertFrom-ClimbFields $line
    $why = @()
    if (-not $OneWindow -and $ExitCode -ne 0) { $why += "exit code $ExitCode" }
    if (-not $done) { $why += "no 'journey done' line" } elseif ($done -notmatch 'journey done ok=true\b') { $why += 'the journey done line is not ok=true' }
    if (-not $line) { $why += "no 'journey climber' line" }
    return @{
        Ok = ($why.Count -eq 0); CheatFree = (Get-ClimbWord $f 'cheat_free'); Granted = (Get-ClimbCount $f 'granted'); Place = (Get-ClimbCount $f 'place')
        RecoveryPlace = (Get-ClimbCount $f 'recovery_place'); Level = (Get-ClimbCount $f 'level'); Stop = (Get-ClimbWord $f 'stop'); Line = $line; Why = ($why -join '; ')
    }
}

function Test-ClimbMayLevelUp {
    <#
      The rule that lets step 3 start (0-R3): the creation read granted=0, and the climber journey read cheat_free=yes granted=0 place=0 recovery_place=0, in THIS run. A count the logs did not give is a refusal,
      not a zero. Returns @{ Allowed; Why }.
    #>
    param($Create, $Journey)
    $why = @()
    if ($null -eq $Create -or -not $Create.Ok) { $why += "step 1 (the creation) did not finish ok ($(if ($Create) { $Create.Why } else { 'not run' }))" }
    elseif ($Create.Granted -ne 0) { $why += "step 1 read granted=$(if ($null -eq $Create.Granted) { 'unread' } else { $Create.Granted }), not 0" }
    if ($null -eq $Journey -or -not $Journey.Ok) { $why += "step 2 (the climber journey) did not finish ok ($(if ($Journey) { $Journey.Why } else { 'not run' }))" }
    else {
        foreach ($pair in @(@('Granted', 'granted'), @('Place', 'place'), @('RecoveryPlace', 'recovery_place'))) {
            if ($Journey[$pair[0]] -ne 0) { $why += "step 2 read $($pair[1])=$(if ($null -eq $Journey[$pair[0]]) { 'unread' } else { $Journey[$pair[0]] }), not 0" }
        }
        if ($Journey.CheatFree -ne 'yes') { $why += "step 2 read cheat_free=$(if ($null -eq $Journey.CheatFree) { 'unread' } else { $Journey.CheatFree }), not yes" }
    }
    return @{ Allowed = ($why.Count -eq 0); Why = ($why -join '; ') }
}

function Get-ClimbGameGate {
    <#
      -OneWindow (M6 onscreen start): the game's own gate line, 'climber start: gate level_up=allowed|refused ...' (ClimberStartGate: the same rule as Test-ClimbMayLevelUp, enforced in the process). Returns @{ Word = 'allowed'|'refused'|$null; Line }.
      The script still applies its own rule to the same log's lines; when the two disagree that is a finding (the run says both).
    #>
    param([string] $Text)
    $line = Get-ClimbFirstLine -Text $Text -Pattern 'climber start: gate level_up='
    $word = if ($line -match 'level_up=(allowed|refused)\b') { $Matches[1] } else { $null }
    return @{ Word = $word; Line = $line }
}

function ConvertTo-ClimbOneWindowCommand {
    <#
      M6 onscreen start (owner ruling 2026-11-19: the whole run in one window): the one process's tools\play.ps1 arguments, made from the level up command as climb.ps1 finished it (every switch it added to -GameArgs: stays): no -Character (the climber is
      created in the window; the login check enters nobody by name), the one process's hard stop, and --login-check=climber-start --video-pace=<s> (--climber-recreate or --climber-resume when asked, and --climber-start-wait-file when a
      recording must begin first) in front of the game arguments.
    #>
    param([string[]] $LevelUp, [int] $TimeoutSeconds, [double] $Pace = 1.8, [string] $WaitFile = '', [switch] $Recreate, [switch] $Resume)
    if ($WaitFile -match '\s') { throw "the wait file's path has a space, which -GameArgs cannot carry: $WaitFile (give -OutDir without spaces)" }
    $out = New-Object System.Collections.Generic.List[string]
    $found = $false
    for ($i = 0; $i -lt $LevelUp.Count; $i++) {
        $a = $LevelUp[$i]
        if ($a -eq '-Character') { $i++; continue }
        if ($a -eq '-TimeoutSeconds') { $out.Add($a); $out.Add("$TimeoutSeconds"); $i++; continue }
        if ($a -like '-GameArgs:*') {
            $front = '--login-check=climber-start --video-pace=' + $Pace.ToString('0.###', [Globalization.CultureInfo]::InvariantCulture)
            if ($Recreate) { $front += ' --climber-recreate' }
            if ($Resume) { $front += ' --climber-resume' }
            if ($WaitFile) { $front += " --climber-start-wait-file=$WaitFile" }
            $out.Add('-GameArgs:' + $front + ' ' + $a.Substring('-GameArgs:'.Length))
            $found = $true
            continue
        }
        $out.Add($a)
    }
    if (-not $found) { throw 'the level up command has no -GameArgs: to add the climber start to' }
    return [string[]] $out.ToArray()
}

function Get-ClimbLevelUpVerdict {
    <# Step 3 (the play host's level-up job): the last [ladder] line (level, rung) and the autopilot's done line (ok, kills, deaths, granted, places). Returns @{ Ok; LevelFirst; Level; Rung; Kills; Deaths; Granted; Places; Stop; Line; Why }. #>
    param([string] $Text, [int] $ExitCode)
    $ladder = Get-ClimbLine -Text $Text -Pattern '\[ladder\] at='
    $first = Get-ClimbFirstLine -Text $Text -Pattern '\[ladder\] at='
    $done = Get-ClimbLine -Text $Text -Pattern 'autopilot done ok='
    $armor = Get-ClimbLine -Text $Text -Pattern 'buff: pass: casts='   # M6 7 AK (report-only, a new judge): the last pass's armor buffs and expected damage factor
    $cycle = Get-ClimbLine -Text $Text -Pattern 'autopilot cycle n='   # M6 2 e: the last cycle line's casters=<n> (a state read; '?' or absent: unread, $null)
    $l = ConvertFrom-ClimbFields $ladder
    $d = ConvertFrom-ClimbFields $done
    $why = @()
    if ($ExitCode -ne 0) { $why += "exit code $ExitCode" }
    if (-not $done) { $why += "no 'autopilot done' line" } elseif ((Get-ClimbWord $d 'ok') -ne 'yes') { $why += "autopilot done ok=$(Get-ClimbWord $d 'ok') stop=$(Get-ClimbWord $d 'stop')" }
    if (-not $ladder) { $why += "no '[ladder]' line" }
    return @{
        Ok = ($why.Count -eq 0); LevelFirst = (Get-ClimbCount (ConvertFrom-ClimbFields $first) 'level'); Level = (Get-ClimbCount $l 'level'); Rung = (Get-ClimbWord $l 'rung')
        Casters = (Get-ClimbCount (ConvertFrom-ClimbFields $cycle) 'casters'); ArmorBuffs = $(if ($armor -match 'armor_buffs=\S+ damage_factor=[0-9.]+') { $Matches[0] } else { $null }); HealthByLevel = (Get-ClimbHealthByLevel -Text $Text)
        RungChanges = ([regex]::Matches([string]$Text, 'autopilot travel: check after the rung change: present in')).Count   # M6 7 AC (report-only, D27): each rung change that arrived on a ground (the climb out, a corpse trip's, the move-on's), counted from the log
        Kills = (Get-ClimbCount $d 'kills'); Deaths = (Get-ClimbCount $d 'deaths'); Granted = (Get-ClimbCount $d 'granted'); Places = (Get-ClimbCount $d 'places'); Stop = (Get-ClimbWord $d 'stop')
        Line = $ladder; Why = ($why -join '; ')
    }
}

function Get-ClimbM6Verdict {
    <# One fresh window. Check every rung, including a run with a clean final rung after a dirty one. #>
    param([string] $Text, [int] $ExitCode, [ValidateRange(80, 275)] [int] $TargetLevel = 80)
    $why = @()
    $create = Get-ClimbCreateVerdict -Text $Text -ExitCode $ExitCode -OneWindow
    $journey = Get-ClimbJourneyVerdict -Text $Text -ExitCode $ExitCode -OneWindow
    $gate = Test-ClimbMayLevelUp -Create $create -Journey $journey
    $end = Get-ClimbLevelUpVerdict -Text $Text -ExitCode $ExitCode
    if (-not $create.Ok -or $create.Level -ne 1 -or $create.Line -notmatch '\bfresh=(created|recreated)\b') { $why += "expected a fresh level 1 character $($create.Why)" }
    if (-not $journey.Ok) { $why += $journey.Why }
    if (-not $gate.Allowed) { $why += $gate.Why }
    if ((Get-ClimbGameGate $Text).Word -ne 'allowed' -or [regex]::Matches($Text, 'climber start: gate level_up=').Count -ne 1) { $why += 'expected one allowed start' }
    if (-not $end.Ok) { $why += $end.Why }
    if ($end.Stop -ne 'level' -or $end.Level -lt $TargetLevel -or $end.Line -notmatch 'at=done\b') { $why += "expected level stop at $TargetLevel or higher" }
    # The scenario emits "autopilot decision" for its own purchases and rated hunts.
    # Never infer origin from an ID. Legacy accepted orders also disqualify a run.
    if ($Text -match 'autopilot abandoned|autopilot order: [^\r\n]*: taken at the ') { $why += 'abandonment or player order' }

    $runs = [regex]::Matches($Text, 'autopilot done ok=[^\r\n]*')
    if ($runs.Count -eq 0 -or $runs.Count -ne [regex]::Matches($Text, 'autopilot start: ').Count) { $why += 'unmatched autopilot starts and stops' }
    $last = @{}
    $expected = @{ ok = 'yes'; proof_character = 'Qwinnie'; granted = '0'; places = '0'; interrupted = '0'; cheat_free = 'yes'; player_rules = 'yes' }
    for ($i = 0; $i -lt $runs.Count; $i++) {
        $last = ConvertFrom-ClimbFields $runs[$i].Value
        foreach ($key in $expected.Keys) {
            if ($last[$key] -ne $expected[$key]) { $why += "run $($i+1) expected $key=$($expected[$key])" }
        }
        if ($i -lt $runs.Count - 1 -and $last['stop'] -notlike 'rung-moved:*') { $why += "unexpected stop in run $($i+1)" }
    }
    $level = Get-ClimbCount $last 'proof_level'
    if ($null -eq $level -or $level -ne $end.Level) { $why += 'final level missing or inconsistent' }
    if ($last['wand'] -ne 'yes') { $why += 'Atlan wand unconfirmed' }
    if ($last['villa'] -ne 'yes') { $why += 'owned villa unconfirmed' }
    # The clock can stop on a reward that skips level 80. Read its first stop, independently of the later level verdict.
    $clock = ConvertFrom-ClimbFields (Get-ClimbFirstLine $Text '\[video\] video timer: stopped at the level by the level message,')
    $seconds = Get-ClimbCount $clock 'seconds'
    $timeTo80 = if ($clock['stops_at'] -eq '80' -and (Get-ClimbCount $clock 'level') -ge 80 -and $seconds -ge 0) { $seconds }
    return [ordered]@{ Ok = ($why.Count -eq 0); Target = $TargetLevel; Level = $level; TimeTo80Seconds = $timeTo80; Wand = $last['wand']; Villa = $last['villa']; Runs = $runs.Count; Stop = $end.Stop; Why = ($why -join '; ') }
}

function Get-ClimbHealthByLevel {
    <#
      M6 7 R (report-only, D27): the maximum health at each level the level-up log reached, 'level:health' joined by commas ('6:17,7:24'); '' when the log gives none. The reads are the [ladder] lines' health= and the level-up spend's own line
      ('ladder: level-up spend: level 7: ... health=24'): the last read of a level wins (the spend's raises come before its line). A '?' is unread and never counted.
    #>
    param([string] $Text)
    $levels = [ordered]@{}
    foreach ($m in [regex]::Matches([string]$Text, '(?m)(?:\[ladder\] at=\S+ n=\d+ level=|ladder: level-up spend: level )(?<l>\d+)\b[^\r\n]*? health=(?<h>\d+)')) { $levels[$m.Groups['l'].Value] = $m.Groups['h'].Value }
    return (@($levels.Keys | Sort-Object { [int]$_ } | ForEach-Object { "${_}:$($levels[$_])" }) -join ',')
}

function Format-ClimbVerdict {
    <#
      The one summed line (report-only, D27): '[climb] verdict level_start= level_end= rung= kills= deaths= granted= place= recovery_place= minutes=' (then 'casters=' when the level-up log's last cycle line carries it, M6 2 e; 'health_by_level=' when the log gives health, M6 7 R). $Create and $Journey may be $null (-SkipCreate): their counts are then
      not in the sum, and the line says so with 'skipped=create,journey'. A count no log gave is 'n/a', never 0.
    #>
    param($Create, $Journey, $LevelUp, [double] $Minutes)
    $text = { param($v) if ($null -eq $v) { 'n/a' } else { "$v" } }
    $sum = {
        param($values)
        $all = @($values)
        $known = @($all | Where-Object { $null -ne $_ })
        if ($known.Count -ne $all.Count) { return 'n/a' }
        return "$([int]($known | Measure-Object -Sum).Sum)"
    }
    $levelStart = if ($Journey) { & $text $Journey.Level } elseif ($Create) { & $text $Create.Level } else { 'n/a' }
    $granted = & $sum @($(if ($Create) { $Create.Granted } else { 0 }), $(if ($Journey) { $Journey.Granted } else { 0 }), $(if ($LevelUp) { $LevelUp.Granted } else { 0 }))
    $place = & $sum @($(if ($Journey) { $Journey.Place } else { 0 }), $(if ($LevelUp) { $LevelUp.Places } else { 0 }))
    $recovery = & $sum @($(if ($Journey) { $Journey.RecoveryPlace } else { 0 }))   # the autopilot's done line carries no recovery_place field: steps 1-2 only
    $rung = if ($LevelUp -and $LevelUp.Rung) { $LevelUp.Rung } else { 'n/a' }
    $minutesText = [math]::Round($Minutes, 1).ToString([Globalization.CultureInfo]::InvariantCulture)
    $line = "[climb] verdict level_start=$levelStart level_end=$(if ($LevelUp) { & $text $LevelUp.Level } else { 'n/a' }) rung=$rung kills=$(if ($LevelUp) { & $text $LevelUp.Kills } else { 'n/a' }) deaths=$(if ($LevelUp) { & $text $LevelUp.Deaths } else { 'n/a' }) granted=$granted place=$place recovery_place=$recovery minutes=$minutesText"
    if ($LevelUp -and $LevelUp.ArmorBuffs) { $line += " $($LevelUp.ArmorBuffs)" }   # M6 7 AK (report-only)
    if ($LevelUp -and $null -ne $LevelUp.Casters) { $line += " casters=$($LevelUp.Casters)" }   # M6 2 e (report-only): the level-up log's last cycle line carries it
    if ($LevelUp -and $LevelUp.HealthByLevel) { $line += " health_by_level=$($LevelUp.HealthByLevel)" }   # M6 7 R (report-only)
    if (-not $Create -or -not $Journey) { $line += ' skipped=create,journey' }
    if ($LevelUp -and $null -ne $LevelUp.RungChanges) { $line += " rung_changes=$($LevelUp.RungChanges)" }   # M6 7 AC (report-only): the rung changes the level-up log shows arrived; no judge reads it (a gate that wants 'two' reads this number)
    return $line
}

function Get-ClimbCommands {
    <#
      The three command lines as argument arrays: Create and Journey are dotnet's; LevelUp is pwsh's (tools\play.ps1). $PlayTimeoutSeconds is play.ps1's hard stop. Notes holds a line for each launcher switch that
      overrides the settings file. -File is the climber's settings file as Read-AutopilotSettingsFile read it (tools\lib\AutopilotSettings.psm1), or $null: a key the file holds decides, so its option is not passed,
      unless the switch was given (-Given names the switches given: TargetLevel, Minutes, NoLoot, NoBuffBot), which is passed and noted. -System picks the file's [Display] values (pc or mac). -Settings passes --settings.
      -AllowStaleBuild passes tools\play.ps1 -AllowStaleBuild (docs/development.md, "The build stamp"). -Recreate passes --climber-recreate to the creation.
    #>
    param([int] $Minutes, [int] $TargetLevel, [int] $PlayTimeoutSeconds, [switch] $NoLoot, [switch] $NoQuests, [string] $Quests = '', [switch] $NoBuffBot, [switch] $DenRun, [switch] $DenRunRehearse, [string] $Climber = 'Winnie', [string] $SteerRun = '', [switch] $NoOrders, [switch] $Record,
        $File = $null, [string] $System = 'pc', [string[]] $Given = @(), [string] $Resolution = '', [switch] $FullScreen, [int] $UiScale = 0, [string] $Settings = '', [switch] $AllowStaleBuild, [string] $SettingsFile = '', [switch] $Recreate)
    $who = Get-ClimbClimber -Name $Climber
    $headless = @('run', '--disable-build-servers', '--no-build', '--project', 'src/Lifestone.Headless', '--')
    $notes = @()
    $fileName = if ($File -and $File.Path) { Split-Path -Leaf $File.Path } else { '' }
    # A switch the file decides is passed only when the launcher's own switch was given; then it overrides the file, and the game logs that too.
    $decides = {
        param([string] $Key, [string] $Switch, [string] $Option)
        if (-not (Test-AutopilotSettingDecides -File $File -Key $Key)) { return $true }
        if ($Given -contains $Switch) { $script:climbNotes += "-$Switch overrides $fileName's $Key = $($File.Settings[$Key]) for the run"; return $true }
        return $false
    }
    $script:climbNotes = @()
    $gameArgs = '--autopilot-job=level-up --autopilot-start'
    if ($Settings) { $gameArgs += " --settings=$Settings" }
    if (& $decides 'stop_after_minutes' 'Minutes' '--autopilot-minutes') { if ($Minutes -gt 0) { $gameArgs += " --autopilot-minutes=$Minutes" } }   # 0: no time rule (the option's own default)
    if (& $decides 'stop_at_level' 'TargetLevel' '--autopilot-level') { $gameArgs += " --autopilot-level=$TargetLevel" }
    $gameArgs += ' --max-fps=60 --mute'
    # M6 item 2: the climber loots (the equip pass and the gear floor run on loot trips: the resupply's Gear follows --fight-loot); -NoLoot (tools\climb.ps1) leaves it at the option's default, off.
    if ((& $decides 'loot' 'NoLoot' '--fight-loot') -and -not $NoLoot) { $gameArgs += ' --fight-loot=on' }
    if ($who.Name -ne $script:Climbers[0].Name) { $gameArgs += " --autopilot-climber=$($who.Name)" } # as the row spells it: the job plays only the exact name
    # The watched run: the desk opens for looking (its controls refused), it takes the command orders (tools\order.ps1: trip, rebuff, quest <key>, ladder, ...; -NoOrders turns them off), and the screenshots are retail's native size.
    if ($SteerRun) { $gameArgs += " --autopilot-steer-dir=cache/avatar/$SteerRun --autopilot-steer-observe --autopilot-stop-file=cache/avatar/$SteerRun/stop" }
    if ($SteerRun -and -not $NoOrders) { $gameArgs += ' --autopilot-steer-orders' }
    # A watched or recorded run plays at 1920x1080: the video's chat and timer are laid out for 1080. Any other run keeps the checks' 800x600. A climber's settings file's [Display] decides over both, and a recording
    # stays at 1920x1080 whatever the file says (its layout is for 1080). -Resolution, -FullScreen and -UiScale win over the file.
    $defaultSize = if ($SteerRun -or $Record) { @('-Resolution', '1920x1080') } else { @() }
    $display = Get-AutopilotDisplayPlan -File $File -System $System -Resolution $(if ($Record -and -not $Resolution -and -not $FullScreen) { '1920x1080' } else { $Resolution }) -FullScreen:$FullScreen -UiScale $UiScale -DefaultWindow $defaultSize
    $size = @($display.Window | Where-Object { $_ })
    # A watched run of a climber that plays on screen uses the normal screen position while keeping the automated run silent.
    if ($SteerRun -and $who.OnScreen) { $size = @('-OnScreen') + $size }
    $script:climbNotes += @($display.Notes)
    if ($null -ne $display.UiScale) { $gameArgs += " --ui-scale=$($display.UiScale)" }
    # M6 item 14 S3: the sprint (-NoQuests: no quest errand from home, no trophy want; the Academy and the Pathwarden chest of step 2 stay) and the buff bot's option. The bot is on by default in both the creation
    # (its skill order: Life Magic, Item Enchantment, Mana Conversion, Creature Enchantment) and the level up job; -NoBuffBot passes --autopilot-buff-bot=off to both, so the character is created and trained in the order of before.
    if ($NoQuests) { $gameArgs += ' --autopilot-ladder-quests=off' }
    # M6 14 guard task: a selection (-Quests: only the quests it names, by the quest catalog's keys or the group tusks; a kill task it names is run). The game checks the keys; this checks only the form.
    if ($Quests) {
        if ($NoQuests) { throw '-Quests is a selection and -NoQuests the sprint: give one of them' }
        if ($Quests -notmatch '^[a-z0-9]+(-[a-z0-9]+)*(,[a-z0-9]+(-[a-z0-9]+)*)*$') { throw "-Quests: '$Quests' is not a list of quest keys (lower-case words joined by '-', the keys by ',', as tusks,tusker-guard-kill-task)" }
        $gameArgs += " --autopilot-ladder-quests=$Quests"
    }
    # The buff bot: the file's buff_bot decides the job's; the creation (its skill order) follows the same word.
    $botOff = $NoBuffBot -or ((Test-AutopilotSettingDecides -File $File -Key 'buff_bot') -and $File.Settings['buff_bot'] -eq 'off')
    if ((& $decides 'buff_bot' 'NoBuffBot' '--autopilot-buff-bot') -and $NoBuffBot) { $gameArgs += ' --autopilot-buff-bot=off' }
    # M6 item 14 (the owner, 2026-11-12): the den run's order, off by default: the level up job does the trip home, the buff bot, her own pass and one run to the Black Spawn Den's entrance, ties there and stops
    # (den-run:tied, or the failure's name). The level stop rule is not read while the order stands.
    if ($DenRun) { $gameArgs += ' --autopilot-den-run' }
    # The den run's rehearsal: the order with its road cut short of the Desert March Portal at Danby's Outpost, then home (den-run:rehearsed).
    if ($DenRunRehearse) { $gameArgs += ' --autopilot-den-run-rehearse' }
    $createArgs = @('--scenario=climber-create', "--account=$($who.Account)", '--fresh-character') + @(if ($Recreate) { '--climber-recreate' })
    if ($botOff) { $createArgs += '--autopilot-buff-bot=off' }
    # The headless host has no store for her settings file: -SettingsFile (the repository-relative path of the file the game plays her by) is its --settings-file, whose plays_as, cheat_free and creation keys are her policy there.
    $journeyArgs = @('--scenario=journey', "--journey=$($who.Journey)", "--account=$($who.Account)")
    if ($SettingsFile) { $createArgs += "--settings-file=$SettingsFile"; $journeyArgs += "--settings-file=$SettingsFile" }
    return @{
        Notes   = @($script:climbNotes)
        Create  = $headless + $createArgs
        Journey = $headless + $journeyArgs
        LevelUp = @('-NoProfile', '-File', 'tools/play.ps1', '-Account', $who.Account, '-Character', $who.Name, '-Offscreen', '-IsolateUserData', '-KeepServer', '-NoBuild') + @(if ($AllowStaleBuild) { '-AllowStaleBuild' }) + @('-TimeoutSeconds', "$PlayTimeoutSeconds") + $size + @("-GameArgs:$gameArgs")
    }
}

function Add-ClimbTrial {
    <#
    M6 item 14 (the owner, 2026-11-13): the trial switch. Appends --autopilot-trial-ground=<key> --autopilot-trial-minutes=<n> to the level up job's game arguments (the LevelUp command's -GameArgs:), so the job hunts
    that later rung's ground for n minutes of fight time from her first kill there, then returns to the ladder's rung. The game reads the trial's rules and refuses it by name; this checks only the key's form.
    #>
    param([hashtable] $Commands, [string] $TrialGround, [int] $TrialMinutes = 30)
    if ($TrialGround -notmatch '^[a-z0-9]+(-[a-z0-9]+)*$') { throw "-TrialGround: '$TrialGround' is not a ground key (lower-case words joined by '-', as tusker-quarters)" }
    if ($TrialMinutes -lt 1 -or $TrialMinutes -gt 1440) { throw "-TrialMinutes: $TrialMinutes is not 1 to 1440" }
    $levelUp = @($Commands.LevelUp)
    $at = -1
    for ($i = 0; $i -lt $levelUp.Count; $i++) { if ($levelUp[$i] -like '-GameArgs:*') { $at = $i } }
    if ($at -lt 0) { throw 'the level up command has no -GameArgs: to add the trial to' }
    $levelUp[$at] += " --autopilot-trial-ground=$TrialGround --autopilot-trial-minutes=$TrialMinutes"
    $Commands.LevelUp = $levelUp
    return $Commands
}

function Add-ClimbStartQuest {
    <#
    M6 14 (the owner's ruling, 2026-11-16: start the quest on request (a way to trigger the autopilot to start the quest at once)): appends --autopilot-start-quest=<key> to the level up job's game arguments (the LevelUp command's -GameArgs:), so the job runs
    that quest's errand from home at the run's start, after its first audit and buff pass, and then goes on with the ladder. The game checks the key against the quest catalog and the quest's level gate and refuses by name;
    this checks only the key's form.
    #>
    param([hashtable] $Commands, [string] $StartQuest)
    if ($StartQuest -notmatch '^[a-z0-9]+(-[a-z0-9]+)*$') { throw "-StartQuest: '$StartQuest' is not a quest key (lower-case words joined by '-', as atlan-wand)" }
    $levelUp = @($Commands.LevelUp)
    $at = -1
    for ($i = 0; $i -lt $levelUp.Count; $i++) { if ($levelUp[$i] -like '-GameArgs:*') { $at = $i } }
    if ($at -lt 0) { throw 'the level up command has no -GameArgs: to add the start quest to' }
    $levelUp[$at] += " --autopilot-start-quest=$StartQuest"
    $Commands.LevelUp = $levelUp
    return $Commands
}

function Add-ClimbHoldGrounds {
    <#
    M6 14 (live 2026-11-14 19:43: a death on the Tusker Armory's first visit): appends --autopilot-hold-grounds=<key,key> to the level up job's game arguments, so every way out holds those grounds for the session by name. The game
    checks each key; this checks only their form.
    #>
    param([hashtable] $Commands, [string] $HoldGrounds)
    foreach ($key in ($HoldGrounds -split ',')) {
        if ($key.Trim() -notmatch '^[a-z0-9]+(-[a-z0-9]+)*$') { throw "-HoldGrounds: '$key' is not a ground key (lower-case words joined by '-', as tusker-armory)" }
    }
    $levelUp = @($Commands.LevelUp)
    $at = -1
    for ($i = 0; $i -lt $levelUp.Count; $i++) { if ($levelUp[$i] -like '-GameArgs:*') { $at = $i } }
    if ($at -lt 0) { throw 'the level up command has no -GameArgs: to add the held grounds to' }
    $levelUp[$at] += " --autopilot-hold-grounds=$(($HoldGrounds -split ',' | ForEach-Object { $_.Trim() }) -join ',')"
    $Commands.LevelUp = $levelUp
    return $Commands
}

function Get-ClimbUserDataFolder {
    <#
      The game's user data in the climb's isolated run (tools\godot.ps1 -IsolateUserData with no slot): where UserPreferences.ini and the character's Autopilot-<character>.ini live. Windows keeps it under the run's
      APPDATA (cache\godot\roaming), macOS under its HOME (Library/Application Support), Linux under its HOME (.local/share), as Get-DoraPreferencesPath reads Dora's slot.
    #>
    param([string] $RepoRoot, [string] $Platform = '')
    $root = Join-Path (Join-Path $RepoRoot 'cache') 'godot'
    $os = if ($Platform) { $Platform } elseif ($IsWindows) { 'windows' } elseif ($IsMacOS) { 'macos' } else { 'linux' }
    $base = switch ($os) {
        'windows' { Join-Path (Join-Path $root 'roaming') 'Godot' }
        'macos' { [IO.Path]::Combine($root, 'home', 'Library', 'Application Support', 'Godot') }
        default { [IO.Path]::Combine($root, 'home', '.local', 'share', 'godot') }
    }
    return [IO.Path]::Combine($base, 'app_userdata', 'Lifestone')
}

function Read-ClimbFileValues {
    <#
      Every line of every section of a settings file, keyed "[section] key" (a [Settings] key bare), lower-cased, a comment cut. [Settings] keeps a key's first line, as the game does; the lines of one key in a
      list section are joined. A line with no "=" is its own key. Read-AutopilotSettingsFile reads only [Settings] and [Display], so it cannot say that a quest or a ground differs.
    #>
    param([string] $Path)
    $values = [ordered]@{}
    $section = ''
    foreach ($raw in (Get-Content -LiteralPath $Path)) {
        $line = ($raw -split '[;#]')[0].Trim().ToLowerInvariant()
        if (-not $line) { continue }
        if ($line.StartsWith('[')) { $section = $line.Trim('[', ']', ' '); continue }
        $eq = $line.IndexOf('=')
        $key = if ($eq -ge 1) { $line.Substring(0, $eq).Trim() } else { $line }
        $value = if ($eq -ge 1) { $line.Substring($eq + 1).Trim() } else { '' }
        $name = if ($section -eq 'settings') { $key } else { "[$section] $key" }
        if (-not $values.Contains($name)) { $values[$name] = $value }
        elseif ($section -ne 'settings') { $values[$name] = "$($values[$name]), $value" }
    }
    return $values
}

function Get-ClimbFileDifferences {
    <#
      How a climber's kept settings file differs from her template, every section of it, as one clause for the climb's log: each key whose value is not the template's (hers, then the template's), each template key
      her file lacks and each key of hers the template does not have, the last two capped at 12 names. Reads both files and changes neither. An empty string when the two agree.
    #>
    param([string] $File, [string] $Template)
    $hers = Read-ClimbFileValues -Path $File
    $base = Read-ClimbFileValues -Path $Template
    $names = { param($keys) $sorted = @($keys | Sort-Object); $shown = ($sorted | Select-Object -First 12) -join ', '; if ($sorted.Count -gt 12) { "$shown and $($sorted.Count - 12) more" } else { $shown } }
    $changed = @($base.Keys | Where-Object { $hers.Contains($_) -and $hers[$_] -ne $base[$_] } | Sort-Object | ForEach-Object { "$_ = $($hers[$_]) (template: $($base[$_]))" })
    $lacks = @($base.Keys | Where-Object { -not $hers.Contains($_) })
    $extra = @($hers.Keys | Where-Object { -not $base.Contains($_) })
    $parts = @()
    if ($changed.Count) { $parts += "$($changed.Count) value(s) differ: " + ($changed -join '; ') }
    if ($lacks.Count) { $parts += "$($lacks.Count) template key(s) missing: " + (& $names $lacks) }
    if ($extra.Count) { $parts += "$($extra.Count) key(s) the template does not have: " + (& $names $extra) }
    return ($parts -join '; ')
}
function Set-ClimbSettingsFile {
    <#
      The climber's settings file (docs/session.md section 220, "A fresh climber's file"): the template named after her (tools\templates\Autopilot-<climber>.ini: Qwinnie's is the sprint's ladder to 126, Winnie's the first file of a
      climber) is copied into her user data when she has no Autopilot-<climber>.ini, and on a fresh run (-Fresh: she is re-created) when the file she has is not the template's: that file is renamed to
      Autopilot-<climber>.ini.before-<UTC time>, never deleted. On a resumed run a file she has is kept, and the line says how it differs from the template. A climber with no template of her own is left to the game, which
      writes a first file that does not say plays_as = climber, so the level up job stops by name until the file does. Returns one line for the climb's log: written, replaced, kept or not-hers.
    #>
    param([string] $UserData, [string] $Climber, [string] $Template, [switch] $Fresh, [switch] $PlanOnly)
    $he = @($script:Climbers | Where-Object { $_.Name -eq $Climber -and $_.Whose -eq 'his' }).Count -gt 0 # the row's Whose, in the lines' three forms
    $she, $her, $hers = if ($he) { 'he', 'his', 'his' } else { 'she', 'her', 'hers' }
    if (-not (Test-Path -LiteralPath $Template)) { return "settings file: not-hers: $Climber has no template $Template, so $her first file is the game's (it does not say plays_as = climber)" }
    $file = Join-Path $UserData "Autopilot-$Climber.ini"
    if (Test-Path -LiteralPath $file) {
        $differs = Get-ClimbFileDifferences -File $file -Template $Template
        if (-not $differs) { return "settings file: kept: $file is $hers already; it says what the template says" }
        if (-not $Fresh) { return "settings file: kept: $file is $hers already; it is not the template's, and $she plays by $her file: $differs" }
        $aside = "$file.before-$([DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss', [Globalization.CultureInfo]::InvariantCulture))Z"
        if ($PlanOnly) { return "settings file: would rename $file to $(Split-Path -Leaf $aside) and write it from $Template (a fresh run; $her file is not the template's: $differs)" }
        Move-Item -LiteralPath $file -Destination $aside
        Copy-Item -LiteralPath $Template -Destination $file
        return "settings file: replaced: $file from $Template (a fresh run); $her old file is ${aside}: $differs"
    }
    if ($PlanOnly) { return "settings file: would write $file from $Template" }
    New-Item -ItemType Directory -Force -Path $UserData | Out-Null
    Copy-Item -LiteralPath $Template -Destination $file
    return "settings file: written: $file from $Template"
}

Import-Module (Join-Path $PSScriptRoot 'AutopilotSettings.psm1') -DisableNameChecking

Export-ModuleMember -Function Get-ClimbClimber, Get-ClimbStartRefusal, Get-ClimbRoleRefusal, Get-ClimbFinishRefusal, Lock-ClimbAccount, Test-ClimbFresh, Get-ClimbKeptLine, Get-ClimbStartFailure, Get-ClimbUserDataFolder, Set-ClimbSettingsFile, Get-ClimbLine, ConvertFrom-ClimbFields, Get-ClimbCount, Get-ClimbCreateVerdict, Get-ClimbJourneyVerdict, Test-ClimbMayLevelUp, Get-ClimbGameGate, ConvertTo-ClimbOneWindowCommand, Get-ClimbLevelUpVerdict, Get-ClimbM6Verdict, Format-ClimbVerdict, Get-ClimbCommands, Add-ClimbTrial, Add-ClimbHoldGrounds, Add-ClimbStartQuest

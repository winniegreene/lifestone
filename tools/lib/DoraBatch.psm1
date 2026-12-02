# tools\dora-batch.ps1's pure parts (docs/session.md section 221): Dora's templates, the batch list, each test's settings file, the progress file and the batch's loop with its
# process, server and cancel hooks given by the caller. Nothing here starts a game or reads the backend.

Set-StrictMode -Version Latest

# The [Settings] and [Display] words a line's overrides may set: docs/session.md section 220's table (AutopilotSettingsFile.Parse is the game's judge of the written file).
# stop_after_minutes is the line's minutes column, so it is not an override.
$script:SettingWords = [ordered]@{
    gates = '^(check|ignore)$'; restock = '^(trip|grant|stop)$'; leave_after_retreats = '^\d+$'; stop_at_level = '^(none|\d+)$'
    loot = '^(on|off)$'; buff_bot = '^(on|off)$'; pick = '^(file|report|rating)$'
}
$script:DisplayWords = [ordered]@{
    pc_window = '^(\d+x\d+|fullscreen)$'; mac_window = '^(\d+x\d+|fullscreen)$'; pc_ui_scale = '^\d+$'; mac_ui_scale = '^\d+$'; graphics = '^(high|default)$'
}

function Get-DoraFileHash([string] $Text) {
    return [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($Text.Replace("`r`n", "`n"))))
}

function Read-DoraTemplate {
    <#
      A Dora template: her build file (the dungeon fit's format, docs/dungeon-fit.md "The build file") with her level. @{ Path; Name; Level; HasStart; Sha256 }. "start", when given, must name the six
      attributes; the build's own reader (BuildGrowth.Parse) judges their values and ignores "level". With no "start" she is DoraBuild.Default. Throws by name on a file that is not a template.
    #>
    param([string] $Path, [int] $TopLevel = 0)
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { throw "template: no file $Path" }
    $text = Get-Content -LiteralPath $Path -Raw
    try { $json = $text | ConvertFrom-Json } catch { throw "template: $Path is not JSON ($($_.Exception.Message))" }
    $levelProperty = $json.PSObject.Properties['level']
    if (-not $levelProperty -or "$($levelProperty.Value)" -notmatch '^\d+$') { throw "template: $Path names no ""level"" (a whole number)" }
    $level = [int]$levelProperty.Value
    if ($level -lt 1 -or ($TopLevel -gt 0 -and $level -gt $TopLevel)) { throw "template: $Path's level $level is outside 1 to $TopLevel (the war mage's ladder, whose rules grow her)" }
    $hasStart = [bool]$json.PSObject.Properties['start']
    if ($hasStart) {
        $names = @($json.start.PSObject.Properties.Name | ForEach-Object { if ($_ -eq 'Willpower') { 'Self' } else { $_ } })
        $missing = @('Strength', 'Endurance', 'Coordination', 'Quickness', 'Focus', 'Self' | Where-Object { $names -notcontains $_ })
        if ($missing.Count -gt 0) { throw "template: $Path's start lacks $($missing -join ', ')" }
    }
    $name = if ($json.PSObject.Properties['name']) { [string]$json.name } else { [IO.Path]::GetFileNameWithoutExtension($Path) }
    return @{ Path = [IO.Path]::GetFullPath($Path); Name = $name; Level = $level; HasStart = $hasStart; Sha256 = (Get-DoraFileHash $text) }
}

function Find-DoraTemplate {
    <# A list's template field as a file: a path from the list's folder (with or without .json), else a name in tools/templates/dora. '' when none is there. #>
    param([string] $Name, [string] $ListFolder, [string] $TemplatesFolder)
    $tries = @()
    if ([IO.Path]::IsPathRooted($Name)) { $tries += $Name, "$Name.json" }
    else { $tries += (Join-Path $ListFolder $Name), (Join-Path $ListFolder "$Name.json"), (Join-Path $TemplatesFolder $Name), (Join-Path $TemplatesFolder "$Name.json") }
    return [string](@($tries | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf }) | Select-Object -First 1)
}

function Read-DoraBatchList {
    <#
      A batch list: one test a line, 'template | ground | minutes | overrides'. Blank lines and lines starting with '#' or ';' are comments. Overrides are words 'key=value' split by spaces, each a
      [Settings] or [Display] key of the settings file with a word it allows. Returns @{ Tests = @(@{ Id; Line; LineNumber; Template; TemplatePath; Ground; Minutes; Overrides }); Problems = @() }.
      A test's id is its place in the list and its ground ('03-tusker-holding'), cut so 'Dora-<id>' fits a settings name (64 characters).
    #>
    param([string] $Path, [string] $TemplatesFolder)
    $result = @{ Tests = @(); Problems = @() }
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { $result.Problems += "list: no file $Path"; return $result }
    $folder = Split-Path -Parent ([IO.Path]::GetFullPath($Path))
    $number = 0
    foreach ($raw in (Get-Content -LiteralPath $Path)) {
        $number++
        $line = $raw.Trim()
        if (-not $line -or $line[0] -in '#', ';') { continue }
        $fields = @($line -split '\|' | ForEach-Object { $_.Trim() })
        if ($fields.Count -lt 3 -or $fields.Count -gt 4) { $result.Problems += "line ${number}: not 'template | ground | minutes | overrides' ($($fields.Count) fields)"; continue }
        $why = @()
        $templatePath = Find-DoraTemplate -Name $fields[0] -ListFolder $folder -TemplatesFolder $TemplatesFolder
        if (-not $fields[0]) { $why += 'no template' } elseif (-not $templatePath) { $why += "template '$($fields[0])' is no file beside the list or in $TemplatesFolder" }
        if ($fields[1] -notmatch '^[a-z0-9]+(-[a-z0-9]+)*$') { $why += "ground '$($fields[1])' is not a ground's key" }
        $minutes = 0
        if ($fields[2] -notmatch '^\d+$' -or [int]$fields[2] -lt 1 -or [int]$fields[2] -gt 1440) { $why += "minutes '$($fields[2])' is not a whole number 1 to 1440" } else { $minutes = [int]$fields[2] }
        $overrides = [ordered]@{ Settings = [ordered]@{}; Display = [ordered]@{} }
        if ($fields.Count -eq 4 -and $fields[3]) {
            foreach ($word in ($fields[3] -split '\s+')) {
                if ($word -notmatch '^([A-Za-z_]+)=(\S+)$') { $why += "override '$word' is not key=value"; continue }
                $key = $Matches[1].ToLowerInvariant(); $value = $Matches[2].ToLowerInvariant()
                $table = if ($script:SettingWords.Contains($key)) { 'Settings' } elseif ($script:DisplayWords.Contains($key)) { 'Display' } else { '' }
                if ($key -eq 'stop_after_minutes') { $why += 'stop_after_minutes is the minutes column, not an override'; continue }
                if (-not $table) { $why += "override '$key' is no [Settings] or [Display] key of the settings file"; continue }
                $pattern = if ($table -eq 'Settings') { $script:SettingWords[$key] } else { $script:DisplayWords[$key] }
                if ($value -notmatch $pattern) { $why += "override $key=$value is not a word $key takes"; continue }
                if ($overrides[$table].Contains($key)) { $why += "override '$key' is given twice"; continue }
                $overrides[$table][$key] = $value
            }
        }
        if ($why.Count -gt 0) { $result.Problems += "line ${number}: $($why -join '; ')"; continue }
        $id = '{0:D2}-{1}' -f ($result.Tests.Count + 1), $fields[1]
        if ($id.Length -gt 58) { $id = $id.Substring(0, 58).TrimEnd('-') }
        $result.Tests += @{ Id = $id; Line = $line; LineNumber = $number; Template = $fields[0]; TemplatePath = $templatePath; Ground = $fields[1]; Minutes = $minutes; Overrides = $overrides }
    }
    if ($result.Tests.Count -eq 0 -and $result.Problems.Count -eq 0) { $result.Problems += "list: $Path holds no test" }
    return $result
}

function Get-DoraLadderRange {
    <#
      The level range of the ladder's rung that holds -Level, 'from-to', read from the war mage's ladder (ladder/war-mage.json: each rung's band; the last runs to top_level). A ground's range must start at
      a rung's first level and end at its last, or the game refuses the band and the committed rungs stand (docs/session.md section 220, "The ranges over the rungs").
    #>
    param([string] $LadderPath, [int] $Level)
    $ladder = Get-Content -LiteralPath $LadderPath -Raw | ConvertFrom-Json
    foreach ($rung in $ladder.rungs) {
        if ($Level -ge [int]$rung.band.from -and $Level -le [int]$rung.band.to) { return "$([int]$rung.band.from)-$([int]$rung.band.to)" }
    }
    throw "ladder: no rung of $LadderPath holds level $Level (top level $($ladder.top_level))"
}

function Get-DoraStopAfterMinutes {
    <#
      A trial's stop_after_minutes for a hunt of -Minutes: a safety cap, minutes x 3 + 30. The hunt order ends the test; its minutes are fight minutes, while the settings file's limit runs on the
      session clock, which also counts her build, the walk in, her rests and her trips to town, so a cap at the hunt's minutes would end the trial before its order does.
    #>
    param([int] $Minutes)
    return $Minutes * 3 + 30
}

function New-DoraTrialSettingsText {
    <#
      A trial's settings file from Dora's base file: the test's ground at -Range, every other ground of [Grounds] 'command', stop_after_minutes at the safety cap over the hunt's -Minutes
      (Get-DoraStopAfterMinutes), and the line's overrides in [Settings] and [Display]. Every other line is kept as written. A key not in its section is added at the section's end, a missing section at
      the file's end.
    #>
    param([string] $BaseText, [string] $Ground, [string] $Range, [int] $Minutes, $Overrides)
    $want = @{ settings = [ordered]@{}; display = [ordered]@{}; grounds = [ordered]@{} }
    if ($Overrides) { foreach ($k in $Overrides.Settings.Keys) { $want.settings[$k] = $Overrides.Settings[$k] }; foreach ($k in $Overrides.Display.Keys) { $want.display[$k] = $Overrides.Display[$k] } }
    $want.settings['stop_after_minutes'] = "$(Get-DoraStopAfterMinutes $Minutes)"
    $want.grounds[$Ground] = $Range
    $seen = @{ settings = @{}; display = @{}; grounds = @{} }
    $lines = [System.Collections.Generic.List[string]]::new()
    $section = ''
    foreach ($raw in ($BaseText -split "`r?`n")) {
        $trim = $raw.Trim()
        if ($trim.StartsWith('[')) { $section = ($trim -split '[;#]')[0].Trim().TrimStart('[').TrimEnd(']').Trim().ToLowerInvariant(); $lines.Add($raw); continue }
        $eq = $raw.IndexOf('=')
        if ($section -in 'settings', 'display', 'grounds' -and $trim -and $trim[0] -notin ';', '#' -and $eq -gt 0) {
            $key = $raw.Substring(0, $eq).Trim()
            $lower = $key.ToLowerInvariant()
            if ($section -eq 'grounds') {
                $lines.Add("$key = $(if ($lower -eq $Ground) { $Range } else { 'command' })")
                $seen.grounds[$lower] = $true
                continue
            }
            if ($want[$section].Contains($lower)) { $lines.Add("$key = $($want[$section][$lower])"); $seen[$section][$lower] = $true; continue }
        }
        $lines.Add($raw)
    }
    while ($lines.Count -gt 0 -and $lines[$lines.Count - 1] -eq '') { $lines.RemoveAt($lines.Count - 1) }
    foreach ($name in 'settings', 'grounds', 'display') {
        $add = @($want[$name].Keys | Where-Object { -not $seen[$name].ContainsKey($_) })
        if ($add.Count -eq 0) { continue }
        $header = -1
        for ($i = 0; $i -lt $lines.Count; $i++) { if ($lines[$i].Trim() -match '^\[\s*([A-Za-z]+)\s*\]' -and $Matches[1].ToLowerInvariant() -eq $name) { $header = $i } }
        if ($header -lt 0) {
            if ($lines.Count -gt 0) { $lines.Add('') }
            $lines.Add('[' + $name.Substring(0, 1).ToUpperInvariant() + $name.Substring(1) + ']')
            $header = $lines.Count - 1
        }
        $at = $header + 1
        while ($at -lt $lines.Count -and -not $lines[$at].Trim().StartsWith('[')) { $at++ }
        while ($at -gt $header + 1 -and $lines[$at - 1].Trim() -eq '') { $at-- }
        foreach ($key in $add) { $lines.Insert($at, "$key = $($want[$name][$key])"); $at++ }
    }
    return ($lines -join "`n") + "`n"
}

function New-DoraBatchProgress {
    <# A new progress record for the list's tests, every test pending. #>
    param($Tests, [string] $ListPath)
    $rows = @($Tests | ForEach-Object {
            [ordered]@{ id = $_.Id; line = $_.Line; ground = $_.Ground; minutes = $_.Minutes; template = $_.Template; status = 'pending'; interruptions = 0; starts = 0; started_utc = ''; ended_utc = ''; tag = ''; tags = @(); why = '' }
        })
    return [ordered]@{ list = [IO.Path]::GetFullPath($ListPath); created_utc = [datetime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ'); batch = [datetime]::UtcNow.ToString('yyMMddHHmm'); tests = $rows }
}

function Read-DoraBatchProgress {
    <# The progress file as ordered tables, or $null when there is none. #>
    param([string] $Path)
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return $null }
    $raw = Get-Content -LiteralPath $Path -Raw
    $json = if ((Get-Command ConvertFrom-Json).Parameters.ContainsKey('DateKind')) { $raw | ConvertFrom-Json -AsHashtable -DateKind String } else { $raw | ConvertFrom-Json -AsHashtable }
    # An older ConvertFrom-Json (no -DateKind) reads an ISO time as a DateTime: each is turned back into the file's UTC text.
    $text = { param($v) if ($v -is [datetime]) { $v.ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ', [Globalization.CultureInfo]::InvariantCulture) } else { [string]$v } }
    $json.created_utc = & $text $json.created_utc
    $json.tests = @($json.tests | ForEach-Object { $_.tags = @($_.tags); $_.started_utc = & $text $_.started_utc; $_.ended_utc = & $text $_.ended_utc; $_ })
    return $json
}

function Save-DoraBatchProgress {
    <# Writes the progress file whole: to a new file beside it, then moved over it, so a cut write leaves the last good file. #>
    param($Progress, [string] $Path)
    $temporary = "$Path.new"
    [IO.File]::WriteAllText($temporary, ($Progress | ConvertTo-Json -Depth 6), [Text.UTF8Encoding]::new($false))
    Move-Item -LiteralPath $temporary -Destination $Path -Force
}

function Sync-DoraBatchProgress {
    <#
      The progress for this start: the list's tests matched by id with the file's. A test whose line changed after it started, and a test the file holds that the list does not, are refused by name
      (a new -Out starts afresh); a pending test takes the list's line. A test left 'running' was cut (a reboot, a closed lid): the first time it is set to run again from its start, the second time
      it is 'failed' by name. Returns @{ Progress; Problems = @(); Notes = @() }.
    #>
    param($Progress, $Tests, [string] $ListPath)
    $result = @{ Progress = $Progress; Problems = @(); Notes = @() }
    if ($null -eq $Progress) { $result.Progress = New-DoraBatchProgress -Tests $Tests -ListPath $ListPath; return $result }
    $byId = @{}
    foreach ($row in $Progress.tests) { $byId[$row.id] = $row }
    $listed = @{}
    $rows = @()
    foreach ($test in $Tests) {
        $listed[$test.Id] = $true
        $row = $byId[$test.Id]
        if ($null -eq $row) {
            $rows += [ordered]@{ id = $test.Id; line = $test.Line; ground = $test.Ground; minutes = $test.Minutes; template = $test.Template; status = 'pending'; interruptions = 0; starts = 0; started_utc = ''; ended_utc = ''; tag = ''; tags = @(); why = '' }
            $result.Notes += "test $($test.Id) is new in the list: pending"
            continue
        }
        if ($row.line -ne $test.Line) {
            if ($row.status -eq 'pending' -and $row.starts -eq 0) { $row.line = $test.Line; $row.ground = $test.Ground; $row.minutes = $test.Minutes; $row.template = $test.Template }
            else { $result.Problems += "test $($test.Id) was '$($row.line)' when it ran ($($row.status)) and the list now says '$($test.Line)': give a new -Out for a changed batch" }
        }
        $rows += $row
    }
    foreach ($row in $Progress.tests) { if (-not $listed.ContainsKey($row.id)) { $result.Problems += "test $($row.id) ('$($row.line)') is in the progress file but not in the list: give a new -Out for a changed batch" } }
    foreach ($row in $rows) {
        if ($row.status -ne 'running') { continue }
        if ($row.interruptions -ge 1) {
            $row.status = 'failed'; $row.ended_utc = [datetime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ')
            $row.why = "interrupted twice: it was running (started $($row.started_utc), run $($row.tag)) when the batch stopped with no end, for the second time; it is not run again"
            $result.Notes += "test $($row.id) failed: $($row.why)"
        }
        else {
            $row.interruptions = 1; $row.status = 'pending'
            $row.why = "interrupted once: it was running (started $($row.started_utc), run $($row.tag)) when the batch stopped with no end; it runs again from its start"
            $result.Notes += "test $($row.id): $($row.why)"
        }
    }
    $result.Progress.tests = $rows
    return $result
}

function Invoke-DoraBatch {
    <#
      Runs the tests not finished, in the list's order: 'pending' and 'cancelled' run, 'done' and 'failed' are finished. Before each test: a cancel asked (-CancelAsked) stops the batch with nothing
      changed, and a server down (-ServerDown returns why, '' when up) stops it by name with the test still pending. Each test is marked running and saved, run (-RunTest returns
      @{ Outcome = done|cancelled|failed; Why; Folder }), marked with its outcome and saved; a finished test with a run folder is measured (-Measure). A cancelled test stops the batch.
      Returns @{ Stop = finished|cancelled|server-down; Why }.
    #>
    param($Progress, [string] $ProgressPath, $Tests, [scriptblock] $RunTest, [scriptblock] $ServerDown, [scriptblock] $CancelAsked, [scriptblock] $Measure = $null, [scriptblock] $Say = { param($l) Write-Host $l })
    $byId = @{}
    foreach ($t in $Tests) { $byId[$t.Id] = $t }
    foreach ($row in $Progress.tests) {
        if ($row.status -in 'done', 'failed') { continue }
        if (& $CancelAsked) { & $Say "[batch] cancelled before $($row.id): nothing was started"; return @{ Stop = 'cancelled'; Why = "cancelled before $($row.id)" } }
        $down = [string](& $ServerDown)
        if ($down) { & $Say "[batch] the server is down: $down. The batch stops; $($row.id) and the tests after it stay as they are (start the server, then run the batch again)"; return @{ Stop = 'server-down'; Why = $down } }
        $row.starts++
        $row.tag = ('b{0}-{1}-{2}' -f $Progress.batch, $row.id, $row.starts)
        if ($row.tag.Length -gt 64) { $row.tag = $row.tag.Substring(0, 64).TrimEnd('-', '.') }
        $row.tags = @($row.tags) + $row.tag
        $row.status = 'running'; $row.started_utc = [datetime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ'); $row.ended_utc = ''
        Save-DoraBatchProgress -Progress $Progress -Path $ProgressPath
        & $Say "[batch] $($row.id) running: $($row.line) (run $($row.tag))"
        $outcome = & $RunTest $byId[$row.id] $row
        $row.status = $outcome.Outcome; $row.why = [string]$outcome.Why; $row.ended_utc = [datetime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ')
        Save-DoraBatchProgress -Progress $Progress -Path $ProgressPath
        & $Say "[batch] $($row.id) $($row.status)$(if ($row.why) { ": $($row.why)" })"
        if ($row.status -in 'done', 'failed' -and $Measure -and $outcome.Folder -and (Test-Path -LiteralPath $outcome.Folder)) { & $Measure $byId[$row.id] $row $outcome.Folder }
        if ($row.status -eq 'cancelled') { return @{ Stop = 'cancelled'; Why = $row.why } }
    }
    return @{ Stop = 'finished'; Why = '' }
}

function Wait-DoraBatchChild {
    <#
      Waits for a test's launcher process. A cancel (the -CancelFile, or one Ctrl-C counted by -ReadPresses) writes Dora's stop file (-StopFile), and keeps it written while the launcher runs, since the
      launcher clears a stale stop file before her game starts: she goes home at her next safe point and logs off, and the launcher returns. A second Ctrl-C kills the launcher and what it started at once.
      -OnTick runs each poll (the console's new lines). Returns @{ Cancelled; Hard; Why; ExitCode }.
    #>
    param([Diagnostics.Process] $Process, [string] $CancelFile, [string] $StopFile, [scriptblock] $ReadPresses = { 0 }, [scriptblock] $OnTick = $null, [int] $PollMilliseconds = 500)
    $state = @{ Cancelled = $false; Hard = $false; Why = ''; ExitCode = $null }
    while (-not $Process.WaitForExit($PollMilliseconds)) {
        if ($OnTick) { & $OnTick }
        $presses = [int](& $ReadPresses)
        if (-not $state.Cancelled -and $CancelFile -and (Test-Path -LiteralPath $CancelFile)) { $state.Cancelled = $true; $state.Why = "cancelled by the cancel file $CancelFile" }
        elseif (-not $state.Cancelled -and $presses -gt 0) { $state.Cancelled = $true; $state.Why = 'cancelled by Ctrl-C'; $presses-- }
        if ($state.Cancelled -and $presses -gt 0) {
            $state.Hard = $true; $state.Why += '; stopped at once by a second Ctrl-C'
            try { $Process.Kill($true) } catch { }
            break
        }
        if ($state.Cancelled -and -not (Test-Path -LiteralPath $StopFile)) {
            New-Item -ItemType Directory -Force -Path (Split-Path -Parent $StopFile) | Out-Null
            Set-Content -LiteralPath $StopFile -Value "the batch was cancelled: $($state.Why)" -Encoding utf8
        }
    }
    $Process.WaitForExit()
    if ($OnTick) { & $OnTick }
    $state.ExitCode = $Process.ExitCode
    return $state
}

Export-ModuleMember -Function Read-DoraTemplate, Find-DoraTemplate, Read-DoraBatchList, Get-DoraLadderRange, Get-DoraStopAfterMinutes, New-DoraTrialSettingsText, New-DoraBatchProgress, Read-DoraBatchProgress, Save-DoraBatchProgress, Sync-DoraBatchProgress, Invoke-DoraBatch, Wait-DoraBatchChild

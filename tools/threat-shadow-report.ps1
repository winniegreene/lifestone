<#
.SYNOPSIS
    Counts the threat board's shadow lines of finished logs: per lane, the asks that agreed and differed, the differing
    episodes, and each episode's cause.

.DESCRIPTION
    The reader of the live gate that each detector's move onto the threat board waits for
    (docs/automation-engine.md, E2, TODO(engine-threat-flip)). Reads the game's console or log text, never writes, never
    touches the network, and never opens a file it was not given. Give it finished logs only.

    The lines it reads (src/Lifestone.Client/Session/Threat/ThreatShadow.cs and ThreatDetectorShadow.cs):
      - a difference:        threat-shadow: <lane>: <what the detector said>, the board says <what the board says>[ (+N change(s) inside 1 s not written)]
      - its end:             threat-shadow: <lane>: agrees again after <s> s (<n> ask(s) differed)
      - an owner's counts:   threat-shadow: <owner>: its asks: threat_shadow_agree=<n> threat_shadow_differ=<n> (agreed/differed by detector: <lane> <a>/<d>, ...)
      - the cycle line:      autopilot cycle n=<n> ... threat_shadow_agree=<n> threat_shadow_differ=<n>
      - a lane that failed:  threat-shadow: <lane>: TODO(threat-shadow-failed): ...
    A line may carry any prefix (a timestamp, a level, a category); the token "threat-shadow: " is found anywhere in it.

    Where the ask totals come from. The lane's own counts are never logged. An owner logs the asks of its lanes since it
    began: the fight, the death handler and the quest leg each write one line when they end, and their marks are never
    moved (ThreatShadowShare.Remark is called by the outer loop's cycle share only), so each owner line is its instance's
    asks and the lines of one log are summed. The outer loop's cycle line is the vitals-guard lane's asks since the last
    cycle line (the cycle share holds that one lane and is re-marked at each line), so those are summed too. Nothing here is
    cumulative, so nothing is summed twice. Asks of an instance that never wrote its line (a log cut short) are not counted.

    An episode is a run of difference lines of one lane up to the agrees-again line that closes it. Its seconds and asks
    are the closing line's own. The lane writes at most one line a second (ThreatShadowLane.LineGapSeconds): a difference
    that ends inside the gap writes nothing, and a closing line that falls inside the gap is not written, so the episodes
    here are a floor. The changes the lane did not write are totalled from the lines' own "(+N change(s) ... not written)".

    Each episode is classed once, from its start line, by the rules in $ClassRules below (first match wins). A later line
    of an episode that is a class d line is counted apart ("class-d line later").

.PARAMETER Log
    One or more log files; wildcards are allowed. Under pwsh -File list the files after -Log separated by spaces (the first
    binds to -Log, the rest are taken as further files). A log of a run still writing it must not be given.

.PARAMETER Json
    Writes the same figures as JSON to the console and nothing else.

.PARAMETER Show
    How many start lines of class d and class e episodes are printed per lane (default 5). 0 prints none.

.PARAMETER All
    Prints every class d and class e start line.

.EXAMPLE
    pwsh -File tools\threat-shadow-report.ps1 -Log cache\dora\<run>\game-console.txt

.EXAMPLE
    pwsh -File tools\threat-shadow-report.ps1 -Log cache\m6\sprint\<run>\step3-levelup.log -Json
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true, Position = 0)]
    [string[]] $Log,
    [switch] $Json,
    [int] $Show = 5,
    [switch] $All,
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]] $MoreLogs = @()
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$inv = [System.Globalization.CultureInfo]::InvariantCulture

# A distance above this is a creature the session draws nowhere real (the board's reach is "any distance", ThreatBoard.Scan).
$NoPositionMetres = 1000.0

# The class rules, first match wins. Test gets the parsed difference line: .Det (Found, Count, Guid) and .Board (Kind, Metres, Within, BeforeBegan, Guid).
# Doc is the sentence of docs/automation-engine.md (the TODO(engine-threat-flip) paragraph) that names the case as expected.
$ClassRules = @(
    [pscustomobject]@{
        Id = 'd'; Title = 'the board says none, the detector says one or more'
        Doc = 'none: the paragraph names no such case; it is the danger class, the one that would block a flip'
        Test = { param($r) $r.Det.Found -and $r.Board.Kind -eq 'none' }
    },
    [pscustomobject]@{
        Id = 'a'; Title = 'the board heard the attack before the detector began'
        Doc = 'a watch was built after an attack (the board is the session''s; a watch dies with its scenario, its leg or its pre-check)'
        Test = { param($r) (-not $r.Det.Found) -and $r.Board.Kind -in 'standing', 'attacked' -and $null -ne $r.Board.BeforeBegan }
    },
    [pscustomobject]@{
        Id = 'b'; Title = 'the board''s creature has no real position (a distance above 1000 m)'
        Doc = 'not named by the paragraph; the nearest is: a detector keeps a creature by its guid where the notices give the board a name (the fight''s self-defence list: one creature a notice). ThreatBoard.Scan with a reach of any distance counts a creature of a heard name wherever it is drawn'
        Test = { param($r) (-not $r.Det.Found) -and $r.Board.Kind -eq 'standing' -and $r.Board.Metres -gt $NoPositionMetres }
    },
    [pscustomobject]@{
        Id = 'c'; Title = 'the detector counts more than the board does'
        Doc = 'a detector counts what the board does not (the guard counts the travel fight-back''s target unheard, and a creature that may not be attacked)'
        Test = { param($r) $r.Det.Found -and $r.Det.Count -ge 0 -and $r.Board.Kind -eq 'standing' -and $r.Det.Count -gt $r.Board.Within }
    },
    [pscustomobject]@{
        Id = 'e'; Title = 'everything else'
        Doc = 'none: no sentence of the paragraph names it'
        Test = { param($r) $true }
    }
)

# What the same paragraph names for a lane whose detector asks something a board query does not; printed under the table, never in a verdict.
$LaneNotes = [ordered]@{
    'fight-defence'  = 'a detector keeps a creature by its guid where the notices give the board a name (the fight''s self-defence list: one creature a notice)'
    'fight-attackers' = 'the fight''s list is pruned at its next pick: a creature killed or gone since the last pick stays in its count until then, and the board never counts it (a class d line with a kill just before it is that)'
    'fight-refresh'  = 'the buff refresh''s window, which runs from the decision that saw the hit and hears a damage notice only'
    'fight-pull-rest' = 'the pull rest''s line test and hurt target are no parameters of a board query'
    'vitals-guard'   = 'the guard counts the travel fight-back''s target unheard, and a creature that may not be attacked'
    'quest-steps'    = 'the quest steps'' two reaches, 15 m for a bite and 40 m for a spell line, and the shot rule''s drops'
    'death-path'     = 'the death trip''s path ahead, measured to the path and not to her'
}

# The lanes of the current source, in print order; a lane outside it is from another build and is named in the notes.
$KnownLanes = @($LaneNotes.Keys)

$Token = 'threat-shadow: '
$reOwner = [regex]'^(?<owner>[a-z][a-z0-9-]*): its asks: threat_shadow_agree=(?<a>\d+) threat_shadow_differ=(?<d>\d+) \(agreed/differed by detector: (?<by>.*)\)\s*$'
$reAgrees = [regex]'^(?<lane>[a-z][a-z0-9-]*): agrees again after (?<s>[\d.]+) s \((?<n>\d+) ask\(s\) differed\)'
$reFailed = [regex]'^(?<lane>[a-z][a-z0-9-]*): TODO\(threat-shadow-failed\)'
$reDiffers = [regex]'^(?<lane>[a-z][a-z0-9-]*): (?<det>.*?), the board says (?<board>.*)$'
$reUnwritten = [regex]'\(\+(?<n>\d+) change\(s\) inside [\d.]+ s not written\)\s*$'
# The heard clause reads "the creature was heard attacking" (the board answers by creature) and, from logs written before that, "its name heard attacking".
$reStanding = [regex]'^(?<name>.+?) 0x(?<guid>[0-9A-Fa-f]{8}) at (?<m>[\d.]+) m \((?<k>\d+) within (?<reach>any distance|[\d.]+ m)\)(?:, (?:the creature was|its name) heard attacking (?<t>[\d.]+) s ago)?(?:, (?<b>[\d.]+) s before the detector began)?$'
$reAttacked = [regex]'^(?<name>.+?) attacked (?<t>[\d.]+) s ago(?:, (?<b>[\d.]+) s before the detector began)?$'
$reDetNone = [regex]'^none(?: \(its watch hears since [\d.]+ s\))?$'
$reCycle = [regex]'threat_shadow_agree=(?<a>\d+) threat_shadow_differ=(?<d>\d+)'
$reTime = [regex]'^(?<t>\d{4}-\d{2}-\d{2}T[\d:.]+Z)'

function Read-Differs([string] $detWords, [string] $boardWords) {
    $det = [pscustomobject]@{ Found = -not $reDetNone.IsMatch($detWords); Count = -1; Guid = $null }
    if ($detWords -match '\((?<n>\d+) counted\)\s*$') { $det.Count = [int]$Matches['n'] }
    if ($detWords -match '0x(?<g>[0-9A-Fa-f]{8})') { $det.Guid = $Matches['g'].ToUpperInvariant() }
    $board = [pscustomobject]@{ Kind = 'unparsed'; Metres = [double]::NaN; Within = -1; Guid = $null; BeforeBegan = $null; Heard = $false }
    if ($boardWords.StartsWith('none (', [StringComparison]::Ordinal)) {
        $board.Kind = 'none'
    } elseif (($m = $reStanding.Match($boardWords)).Success) {
        $board.Kind = 'standing'
        $board.Metres = [double]::Parse($m.Groups['m'].Value, $inv)
        $board.Within = [int]$m.Groups['k'].Value
        $board.Guid = $m.Groups['guid'].Value.ToUpperInvariant()
        $board.Heard = $m.Groups['t'].Success
        if ($m.Groups['b'].Success) { $board.BeforeBegan = [double]::Parse($m.Groups['b'].Value, $inv) }
    } elseif (($m = $reAttacked.Match($boardWords)).Success) {
        $board.Kind = 'attacked'
        if ($m.Groups['b'].Success) { $board.BeforeBegan = [double]::Parse($m.Groups['b'].Value, $inv) }
    }
    [pscustomobject]@{ Det = $det; Board = $board }
}

function Get-ClassOf($read) {
    foreach ($rule in $ClassRules) {
        if (& $rule.Test $read) { return $rule.Id }
    }
}

# What a class e line is, for the table's count only; a class that names a cause never reaches here.
function Get-Shape($read) {
    if ($read.Board.Kind -eq 'unparsed') { return 'board words not parsed' }
    if (-not $read.Det.Found) {
        if ($read.Board.Kind -eq 'attacked') { return 'detector none; the board names an attack heard' }
        if ($read.Board.Heard) { return 'detector none; the board names a creature heard attacking' }
        return 'detector none; the board names a creature of the ground in reach'
    }

    if ($read.Det.Count -ge 0 -and $read.Board.Kind -eq 'standing' -and $read.Board.Within -gt $read.Det.Count) { return 'the board counts more than the detector' }
    if ($null -ne $read.Det.Guid -and $null -ne $read.Board.Guid -and $read.Det.Guid -ne $read.Board.Guid) { return 'both name a creature, not the same one' }
    return 'other'
}

$paths = [System.Collections.Generic.List[string]]::new()
foreach ($pattern in @($Log) + @($MoreLogs)) {
    $found = @(Resolve-Path -Path $pattern -ErrorAction SilentlyContinue)
    if ($found.Count -eq 0) { throw "no log file matches '$pattern'" }
    foreach ($f in $found) {
        if (Test-Path -LiteralPath $f.Path -PathType Leaf) { $paths.Add($f.Path) }
    }
}
if ($paths.Count -eq 0) { throw 'no log file given' }

$lanes = @{}
function Get-Lane([string] $name) {
    if (-not $lanes.ContainsKey($name)) {
        $lanes[$name] = [pscustomobject]@{
            Name = $name; Agree = [long]0; Differ = [long]0; Counted = $false
            From = [System.Collections.Generic.Dictionary[string, int]]::new()
            Episodes = [System.Collections.Generic.List[object]]::new()
            DifferLines = 0; AgreeLines = 0; Unwritten = [long]0; Failed = [System.Collections.Generic.List[string]]::new()
        }
    }
    return $lanes[$name]
}

$files = [System.Collections.Generic.List[object]]::new()
$notes = [System.Collections.Generic.List[string]]::new()
$unparsed = [System.Collections.Generic.List[string]]::new()
$cycle = [pscustomobject]@{ Lines = 0; Agree = [long]0; Differ = [long]0 }

foreach ($path in $paths) {
    $name = Split-Path -Leaf $path
    $open = @{}
    $count = [pscustomobject]@{ Path = $path; Lines = 0; Shadow = 0; Cycles = 0 }
    $files.Add($count)
    $lineNo = 0
    foreach ($line in [System.IO.File]::ReadLines($path)) {
        $lineNo++
        $at = $line.IndexOf($Token, [StringComparison]::Ordinal)
        if ($at -lt 0) {
            if ($line.Contains('autopilot cycle n=') -and ($c = $reCycle.Match($line)).Success) {
                $cycle.Lines++; $count.Cycles++
                $cycle.Agree += [long]$c.Groups['a'].Value
                $cycle.Differ += [long]$c.Groups['d'].Value
            }
            continue
        }

        $count.Shadow++
        $full = $line.Substring($at + $Token.Length).TrimEnd()
        $rest = $full
        $unwritten = [long]0
        if (($u = $reUnwritten.Match($rest)).Success) {
            $unwritten = [long]$u.Groups['n'].Value
            $rest = $rest.Substring(0, $u.Index).TrimEnd()
        }

        $when = $reTime.Match($line)
        $stamp = if ($when.Success) { $when.Groups['t'].Value } else { '' }

        if (($m = $reOwner.Match($rest)).Success) {
            $owner = $m.Groups['owner'].Value
            $sumA = [long]0; $sumD = [long]0
            foreach ($part in $m.Groups['by'].Value -split ', ') {
                if ($part -match '^(?<lane>\S+) (?<a>\d+)/(?<d>\d+)$') {
                    $lane = Get-Lane $Matches['lane']
                    $lane.Counted = $true
                    $lane.Agree += [long]$Matches['a']; $lane.Differ += [long]$Matches['d']
                    $sumA += [long]$Matches['a']; $sumD += [long]$Matches['d']
                    $label = "$owner owner line"
                    $lane.From[$label] = 1 + $(if ($lane.From.ContainsKey($label)) { $lane.From[$label] } else { 0 })
                } else {
                    $unparsed.Add("${name}:${lineNo} owner breakdown part '$part'")
                }
            }
            if ($sumA -ne [long]$m.Groups['a'].Value -or $sumD -ne [long]$m.Groups['d'].Value) {
                $notes.Add("${name}:${lineNo} the $owner line's per-detector counts ($sumA/$sumD) do not add to its fields ($($m.Groups['a'].Value)/$($m.Groups['d'].Value))")
            }
            continue
        }

        if (($m = $reAgrees.Match($rest)).Success) {
            $lane = Get-Lane $m.Groups['lane'].Value
            $lane.AgreeLines++
            $lane.Unwritten += $unwritten
            if ($open.ContainsKey($lane.Name)) {
                $episode = $open[$lane.Name]
                $episode.Closed = $true
                $episode.Seconds = [double]::Parse($m.Groups['s'].Value, $inv)
                $episode.Asks = [long]$m.Groups['n'].Value
                $open.Remove($lane.Name)
            } else {
                $notes.Add("${name}:${lineNo} an agrees-again line of $($lane.Name) with no difference line before it in this file (the log starts inside the episode, or its start line was not written)")
            }
            continue
        }

        if (($m = $reFailed.Match($rest)).Success) {
            (Get-Lane $m.Groups['lane'].Value).Failed.Add("${name}:${lineNo} $full")
            continue
        }

        if (($m = $reDiffers.Match($rest)).Success) {
            $lane = Get-Lane $m.Groups['lane'].Value
            $lane.DifferLines++
            $lane.Unwritten += $unwritten
            $read = Read-Differs $m.Groups['det'].Value $m.Groups['board'].Value
            if ($open.ContainsKey($lane.Name)) {
                $episode = $open[$lane.Name]
                $episode.Lines++
                if ($read.Det.Found -and $read.Board.Kind -eq 'none') { $episode.DangerLater = $true }
                continue
            }

            $class = Get-ClassOf $read
            $episode = [pscustomobject]@{
                Lane = $lane.Name; File = $name; LineNo = $lineNo; Time = $stamp; Text = $full
                Class = $class; Shape = $(if ($class -eq 'e') { Get-Shape $read } else { '' })
                Closed = $false; Seconds = 0.0; Asks = [long]0; Lines = 1
                DangerLater = $false
            }
            $lane.Episodes.Add($episode)
            $open[$lane.Name] = $episode
            continue
        }

        $unparsed.Add("${name}:${lineNo} $full")
    }

    $count.Lines = $lineNo
}

# The vitals guard's asks have no owner line: they are the cycle lines' fields.
if ($cycle.Lines -gt 0 -and ($cycle.Agree + $cycle.Differ) -gt 0) {
    $guard = Get-Lane 'vitals-guard'
    if (-not $guard.Counted) {
        $guard.Counted = $true
        $guard.Agree = $cycle.Agree; $guard.Differ = $cycle.Differ
        $guard.From['autopilot cycle line'] = $cycle.Lines
    }
}

$unknown = @($lanes.Keys | Where-Object { $_ -notin $KnownLanes } | Sort-Object)
if ($unknown.Count -gt 0) {
    $notes.Add("lanes the current source does not have (a log of another build): $($unknown -join ', '); the cycle line's fields held lanes of its share together before they went, so a vitals-guard total beside them is not that lane's alone")
}
foreach ($lane in $lanes.Values) {
    foreach ($text in $lane.Failed) { $notes.Add("lane $($lane.Name) FAILED and turned itself off for the session: $text") }
}

$order = @($KnownLanes | Where-Object { $lanes.ContainsKey($_) }) + $unknown
$classIds = @($ClassRules | ForEach-Object { $_.Id } | Sort-Object)

function Get-Pct([long] $part, [long] $whole) {
    if ($whole -le 0) { return 'n/a' }
    return [string]::Format($inv, '{0:0.0}%', 100.0 * $part / $whole)
}

# The sum of one property over closed episodes (Measure-Object has no Sum on an empty input).
function Get-Sum([object[]] $items, [string] $property) {
    $sum = 0.0
    foreach ($i in $items) { if ($i.Closed) { $sum += [double]$i.$property } }
    return $sum
}

$report = foreach ($name in $order) {
    $lane = $lanes[$name]
    $episodes = @($lane.Episodes)
    $byClass = [ordered]@{}; $asksByClass = [ordered]@{}; $secondsByClass = [ordered]@{}
    foreach ($id in $classIds) {
        $in = @($episodes | Where-Object { $_.Class -eq $id })
        $byClass[$id] = $in.Count
        $asksByClass[$id] = [long](Get-Sum $in 'Asks')
        $secondsByClass[$id] = [math]::Round((Get-Sum $in 'Seconds'), 1)
    }

    $closed = @($episodes | Where-Object { $_.Closed })
    $asks = if ($lane.Counted) { $lane.Agree + $lane.Differ } else { 0 }
    $percent = if ($lane.Counted -and $asks -gt 0) { [math]::Round(100.0 * $lane.Differ / $asks, 1) } else { $null }
    $later = @($episodes | Where-Object { $_.DangerLater -and $_.Class -ne 'd' }).Count
    $shapes = [ordered]@{}
    foreach ($e in @($episodes | Where-Object { $_.Class -eq 'e' })) {
        $shapes[$e.Shape] = 1 + $(if ($shapes.Contains($e.Shape)) { $shapes[$e.Shape] } else { 0 })
    }

    $share = if ($lane.Counted) { Get-Pct $lane.Differ $asks } else { 'n/a' }
    $verdict = [System.Text.StringBuilder]::new()
    if ($lane.Counted) {
        [void]$verdict.Append("differing share $share ($($lane.Differ) of $asks asks); ")
    } else {
        [void]$verdict.Append('no counter line, so no share; ')
    }
    [void]$verdict.Append("$($episodes.Count) episode(s) ($($closed.Count) closed, $($episodes.Count - $closed.Count) open at the log's end): ")
    [void]$verdict.Append((($classIds | ForEach-Object { "class $_ $($byClass[$_])" }) -join ', '))
    if ($byClass['d'] -eq 0) {
        [void]$verdict.Append('; no danger-class episode')
    } else {
        [void]$verdict.Append("; $($byClass['d']) danger-class episode(s)")
    }
    if ($later -gt 0) { [void]$verdict.Append("; $later more episode(s) carry a class-d line after their start") }

    $limit = if ($All) { [int]::MaxValue } else { [math]::Max(0, $Show) }
    $sample = { param($id) @($episodes | Where-Object { $_.Class -eq $id } | Select-Object -First $limit | ForEach-Object { "$($_.File):$($_.LineNo) $($_.Time) $($_.Text)" }) }

    [pscustomobject]@{
        lane = $name
        agree = if ($lane.Counted) { $lane.Agree } else { $null }
        differ = if ($lane.Counted) { $lane.Differ } else { $null }
        differShare = $share
        differPercent = $percent
        totalsFrom = if ($lane.From.Count -eq 0) { 'none' } else { (($lane.From.GetEnumerator() | Sort-Object Key | ForEach-Object { "$($_.Key)s: $($_.Value)" }) -join '; ') }
        episodes = $episodes.Count
        closed = $closed.Count
        open = $episodes.Count - $closed.Count
        seconds = [math]::Round((Get-Sum $episodes 'Seconds'), 1)
        asksInClosedEpisodes = [long](Get-Sum $episodes 'Asks')
        differLines = $lane.DifferLines
        unwrittenChanges = $lane.Unwritten
        classes = $byClass
        classAsks = $asksByClass
        classSeconds = $secondsByClass
        classEShapes = $shapes
        classDLaterInEpisode = $later
        verdict = $verdict.ToString()
        samples = [ordered]@{ d = @(& $sample 'd'); e = @(& $sample 'e') }
    }
}

$total = @($files | ForEach-Object { $_ })
$result = [ordered]@{
    logs = @($total | ForEach-Object { [ordered]@{ path = $_.Path; lines = $_.Lines; shadowLines = $_.Shadow; cycleLines = $_.Cycles } })
    classRules = @($ClassRules | ForEach-Object { [ordered]@{ id = $_.Id; title = $_.Title; doc = $_.Doc } })
    lanes = @($report)
    laneNotes = $LaneNotes
    notes = @($notes)
    unparsed = @($unparsed)
}

if ($Json) {
    $result | ConvertTo-Json -Depth 8
    return
}

function Out-Cells([object[]] $row, [int[]] $width) {
    $cells = for ($i = 0; $i -lt $row.Count; $i++) { ([string]$row[$i]).PadRight([int]$width[$i]) }
    return ($cells -join '  ').TrimEnd()
}

Write-Output "threat-shadow report: $($total.Count) log file(s)"
foreach ($f in $total) { Write-Output ("  {0}  ({1} lines, {2} shadow lines, {3} cycle lines)" -f $f.Path, $f.Lines, $f.Shadow, $f.Cycles) }
Write-Output ''
Write-Output 'Asks: owner lines (fight, death, quest-leg) are per instance, each counted from its own start, and are summed; cycle lines are per cycle and are summed.'
Write-Output 'Episodes: a run of difference lines up to its agrees-again line; seconds and asks are the closing lines'' own; a floor (the lane writes one line a second at most).'
Write-Output ''

$head = @('lane', 'agree', 'differ', 'share', 'episodes', 'open', 'seconds', 'ep asks', 'a', 'b', 'c', 'd', 'e', 'unwritten', 'totals from')
$rows = @(foreach ($r in $report) {
        , @($r.lane, $(if ($null -eq $r.agree) { 'n/a' } else { $r.agree }), $(if ($null -eq $r.differ) { 'n/a' } else { $r.differ }), $r.differShare, $r.episodes, $r.open, $r.seconds, $r.asksInClosedEpisodes,
            $r.classes['a'], $r.classes['b'], $r.classes['c'], $r.classes['d'], $r.classes['e'], $r.unwrittenChanges, $r.totalsFrom)
    })
$width = @(for ($i = 0; $i -lt $head.Count; $i++) { (@($head[$i]) + @($rows | ForEach-Object { [string]$_[$i] }) | ForEach-Object { $_.Length } | Measure-Object -Maximum).Maximum })
Write-Output (Out-Cells $head $width)
foreach ($row in $rows) { Write-Output (Out-Cells $row $width) }

Write-Output ''
Write-Output 'Verdict per lane:'
foreach ($r in $report) { Write-Output "  $($r.lane): $($r.verdict)" }
foreach ($r in $report) {
    if ($r.classEShapes.Count -gt 0) {
        Write-Output "  $($r.lane) class e by shape: $((($r.classEShapes.GetEnumerator() | ForEach-Object { "$($_.Key) $($_.Value)" }) -join '; '))"
    }
}

Write-Output ''
Write-Output 'Classes (first match wins; docs/automation-engine.md, TODO(engine-threat-flip)):'
foreach ($rule in $ClassRules) { Write-Output "  $($rule.Id): $($rule.Title). Engine doc: $($rule.Doc)" }
Write-Output ''
Write-Output 'What the same paragraph names for a lane (not applied to any count):'
foreach ($name in $order) { if ($LaneNotes.Contains($name)) { Write-Output "  ${name}: $($LaneNotes[$name])" } }

foreach ($id in 'd', 'e') {
    $any = @($report | Where-Object { $_.samples[$id].Count -gt 0 })
    if ($any.Count -eq 0) { continue }
    Write-Output ''
    Write-Output "Class $id start lines (up to $(if ($All) { 'all' } else { [math]::Max(0, $Show) }) per lane):"
    foreach ($r in $any) {
        $of = $r.classes[$id]
        Write-Output "  $($r.lane) ($of episode(s)):"
        foreach ($text in $r.samples[$id]) { Write-Output "    $text" }
    }
}

if ($notes.Count -gt 0) {
    Write-Output ''
    Write-Output 'Notes:'
    foreach ($n in $notes) { Write-Output "  $n" }
}
if ($unparsed.Count -gt 0) {
    Write-Output ''
    Write-Output "Shadow lines of no known shape ($($unparsed.Count)):"
    foreach ($u in ($unparsed | Select-Object -First 20)) { Write-Output "  $u" }
}

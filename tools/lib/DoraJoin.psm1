# tools\dora-join.ps1's pure parts (docs/session.md section 221, "The join"): several batches' measure files joined into one set, and the misses against the bar. Reads and writes files only.

Set-StrictMode -Version Latest

$script:Invariant = [Globalization.CultureInfo]::InvariantCulture
$script:Files = @('grounds.csv', 'kinds.csv', 'packs.csv', 'retreats.csv')
# The bar (m6-plan.md D146, ruling 8; docs/rating.md section 8): kinds fought at least this many times live, seconds a kill within 10 % of live play, damage taken a second within 15 %.
$script:BarKills = 20
$script:BarSeconds = 0.10
$script:BarDamage = 0.15
# A retreat from a pack the simulator gives fewer deaths than this, in percent, is a miss: the pack was rated safe and she left it (docs/session.md section 221, "The join").
$script:SafePackDeathPct = 5.0
# The columns the bar reads: live seconds a kill one at a time, post-stratified on her bolts at each kill so that the quick kills one at a time favours do not stand for all of them (docs/session.md
# section 221), against the simulator's for the spell she cast (its table's row of her_spell, the time to win back the mana out); and its damage on her from one creature in contact. Whether the
# simulator's own pick is her spell shows in sim_spell; the bar judges the kill, not the pick. live_dmg_s and sim_dmg_s_1 rest on all the kind's kills in contact, alone and in packs (docs/session.md
# section 221, "Damage on her over all the kills"); the damage figures of several rows are weighted by the spans each rests on (live_dmg_spans), the seconds by the kills.
$script:BarColumns = [ordered]@{ Seconds = @('live_s_a_kill_strat', 'sim_s_a_kill_her_spell'); Damage = @('live_dmg_s', 'sim_dmg_s_1') }
$script:SpanColumns = @('live_dmg_spans', 'live_dmg_spans_alone', 'live_dmg_left_out')
# A pack's composition is judged on its clear seconds, against the seconds bar, once it has this many engagements timed and cleared; report-only (docs/session.md section 221, "The join").
$script:PackEngagements = 10

function Read-DoraCsvText {
    <# A measure file: @{ Header (its first line); Body (the lines after it, as written) }. #>
    param([string] $Path)
    $lines = @((Get-Content -LiteralPath $Path) | Where-Object { $_ -ne '' })
    if ($lines.Count -eq 0) { return @{ Header = ''; Body = @() } }
    return @{ Header = [string]$lines[0]; Body = @($lines | Select-Object -Skip 1) }
}

function Join-DoraMeasureFiles {
    <#
      Joins the measure files of each folder of -In: for each of grounds.csv, kinds.csv and retreats.csv, the rows of every folder that has it under the one header they share. A header that differs
      from the first folder's is refused by name. Returns @{ Files = @{ <name> = @{ Header; Rows (lines); Batches (the folder of each row) } }; Notes = @() }.
    #>
    param([string[]] $In)
    $result = @{ Files = [ordered]@{}; Notes = @() }
    foreach ($name in $script:Files) {
        $joined = @{ Header = ''; Rows = @(); Batches = @(); From = '' }
        foreach ($folder in $In) {
            $path = Join-Path $folder $name
            if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { $result.Notes += "no $name in $folder"; continue }
            $read = Read-DoraCsvText $path
            if (-not $read.Header) { $result.Notes += "$path is empty"; continue }
            if (-not $joined.Header) { $joined.Header = $read.Header; $joined.From = $path }
            elseif ($read.Header -ne $joined.Header) { throw "join: $path starts with the header '$($read.Header)', and $($joined.From) with '$($joined.Header)': the batches were measured by different tools; join each set apart" }
            $joined.Rows += $read.Body
            $joined.Batches += @($read.Body | ForEach-Object { Split-Path -Leaf ([IO.Path]::GetFullPath($folder)) })
        }
        $result.Files[$name] = $joined
    }
    return $result
}

function ConvertTo-DoraNumber([string] $Text) {
    $t = "$Text".Trim().TrimEnd('%').Trim()
    $n = 0.0
    if ($t -and [double]::TryParse($t, [Globalization.NumberStyles]::Float, $script:Invariant, [ref] $n)) { return $n }
    return $null
}

function Get-DoraSpanWords {
    <# What a group's damage a second rests on, from its summed live_dmg_spans, live_dmg_spans_alone and live_dmg_left_out: '<n> spans, <a> alone, <l> kills in packs left out'. #>
    param([hashtable] $Spans)
    $all = [int]$Spans['live_dmg_spans']; $alone = [int]$Spans['live_dmg_spans_alone']; $left = [int]$Spans['live_dmg_left_out']
    return "$all spans, $alone alone$(if ($left -gt 0) { ", $left kill(s) in packs left out" })"
}

function Get-DoraKindMisses {
    <#
      The kinds one at a time against the bar: rows of the same batch, ground, kind and crowd (the measure's crowd column; a file without it: on_her_max 0 or 1 one at a time, 2 or more packs) are summed, their figures weighted by the kills.
      A one-at-a-time group whose kind has at least 20 kills on that ground in all (ruling 8 counts the kinds fought 20 times; its live seconds a kill are post-stratified over all of them) is a miss when live
      seconds a kill differ from the simulator's by more than 10 % of live, or live damage taken a second by more than 15 %. Pack groups are not judged:
      a kill in a pack is timed from her first cast at it, so the time spent on the others is in it. Returns @{ Misses; Within; Unjudged; Missing; Packs }, where Missing names the bar's columns the
      header lacks and Packs counts the pack groups of 20 kills or more left out.
    #>
    param([string] $Header, [string[]] $Rows, [string[]] $Batches)
    $columns = @($Header -split ',')
    $missing = @($script:BarColumns.Values | ForEach-Object { $_ } | Where-Object { $columns -notcontains $_ })
    $groups = [ordered]@{}
    $parsed = @(if ($Rows.Count -gt 0) { ($Header + "`n" + ($Rows -join "`n")) | ConvertFrom-Csv })
    for ($i = 0; $i -lt $parsed.Count; $i++) {
        $r = $parsed[$i]
        $kills = [int](ConvertTo-DoraNumber $r.kills)
        $on = ConvertTo-DoraNumber $r.on_her_max
        $crowd = if ($columns -contains 'crowd' -and $r.crowd) { $r.crowd } elseif ($null -ne $on -and $on -ge 2) { 'packs' } else { 'one at a time' }
        $key = "$($Batches[$i])|$($r.ground)|$($r.kind)|$crowd"
        if (-not $groups.Contains($key)) { $groups[$key] = @{ Batch = $Batches[$i]; Ground = $r.ground; Kind = $r.kind; Crowd = $crowd; Kills = 0; Sums = @{}; Weights = @{}; Spans = @{} } }
        $g = $groups[$key]
        $g.Kills += $kills
        $spans = if ($columns -contains 'live_dmg_spans') { ConvertTo-DoraNumber $r.live_dmg_spans } else { $null }
        foreach ($c in $script:SpanColumns) { if ($columns -contains $c) { $v = ConvertTo-DoraNumber $r.$c; if ($null -ne $v) { $g.Spans[$c] = [int]($g.Spans[$c]) + [int]$v } } }
        foreach ($c in @($script:BarColumns.Values | ForEach-Object { $_ })) {
            if ($columns -notcontains $c) { continue }
            $v = ConvertTo-DoraNumber $r.$c
            if ($null -eq $v) { continue }
            $weight = if ($script:BarColumns.Damage -contains $c -and $null -ne $spans) { $spans } else { $kills }
            $g.Sums[$c] = [double]($g.Sums[$c]) + $v * $weight
            $g.Weights[$c] = [double]($g.Weights[$c]) + $weight
        }
    }
    $all = @{}
    foreach ($g in $groups.Values) { $k = "$($g.Batch)|$($g.Ground)|$($g.Kind)"; $all[$k] = [int]($all[$k]) + $g.Kills }
    $out = @{ Misses = @(); Within = @(); Unjudged = @(); Missing = $missing; Packs = 0 }
    foreach ($g in $groups.Values) {
        if ($g.Crowd -eq 'packs') { if ($g.Kills -ge $script:BarKills) { $out.Packs++ }; continue }
        $g.Alone = $g.Kills
        $g.Kills = $all["$($g.Batch)|$($g.Ground)|$($g.Kind)"]
        if ($g.Kills -lt $script:BarKills) { continue }
        $mean = @{}
        foreach ($c in $g.Sums.Keys) { if ($g.Weights[$c] -gt 0) { $mean[$c] = $g.Sums[$c] / $g.Weights[$c] } }
        $g.Judged = @(); $g.Over = @(); $g.Waits = @()
        foreach ($what in $script:BarColumns.Keys) {
            $live = $script:BarColumns[$what][0]; $sim = $script:BarColumns[$what][1]
            $bar = if ($what -eq 'Seconds') { $script:BarSeconds } else { $script:BarDamage }
            $words = if ($what -eq 'Seconds') { 'seconds a kill' } else { 'damage taken a second' }
            if (-not ($mean.ContainsKey($live) -and $mean.ContainsKey($sim)) -or $mean[$live] -le 0) { $g.Waits += "$words (no $(if (-not $mean.ContainsKey($live) -or $mean[$live] -le 0) { $live } else { $sim }))"; continue }
            $off = ($mean[$sim] - $mean[$live]) / $mean[$live]
            $line = [string]::Format($script:Invariant, '{0}: live {1:0.00}, simulator {2:0.00}, {3:+0.0;-0.0} %', $words, $mean[$live], $mean[$sim], $off * 100)
            if ($what -eq 'Damage' -and $g.Spans.ContainsKey('live_dmg_spans')) { $line += " (on $(Get-DoraSpanWords $g.Spans))" }
            $g.Judged += $line
            if ([Math]::Abs($off) -gt $bar) { $g.Over += $line }
        }
        if ($g.Over.Count -gt 0) { $out.Misses += $g }
        elseif ($g.Judged.Count -gt 0 -and $g.Waits.Count -eq 0) { $out.Within += $g }
        else { $out.Unjudged += $g }
    }
    return $out
}

function Get-DoraPackMisses {
    <#
      The packs against the seconds bar, report-only: packs.csv rows of the same batch, ground and composition are summed, live and simulated clear seconds weighted by the engagements timed and
      cleared. A group of at least 10 is a miss when the simulator's clear seconds differ from live by more than 10 % of live. Returns @{ Misses; Within; Unjudged; Few }, Few the groups under 10.
    #>
    param([string] $Header, [string[]] $Rows, [string[]] $Batches)
    $groups = [ordered]@{}
    $parsed = @(if ($Rows.Count -gt 0) { ($Header + "`n" + ($Rows -join "`n")) | ConvertFrom-Csv })
    for ($i = 0; $i -lt $parsed.Count; $i++) {
        $r = $parsed[$i]
        $key = "$($Batches[$i])|$($r.ground)|$($r.composition)"
        if (-not $groups.Contains($key)) { $groups[$key] = @{ Batch = $Batches[$i]; Ground = $r.ground; Composition = $r.composition; Engagements = 0; Timed = 0; Live = 0.0; Sim = 0.0; SimWeight = 0; Why = '' } }
        $g = $groups[$key]
        $timed = [int](ConvertTo-DoraNumber $r.timed_clears)
        $g.Engagements += [int](ConvertTo-DoraNumber $r.engagements)
        $g.Timed += $timed
        $live = ConvertTo-DoraNumber $r.live_clear_s_mean
        if ($null -ne $live) { $g.Live += $live * $timed }
        $sim = ConvertTo-DoraNumber $r.sim_clear_s
        if ($null -ne $sim) { $g.Sim += $sim * $timed; $g.SimWeight += $timed }
        elseif (-not $g.Why) { $g.Why = "no sim_clear_s: $(@($r.source -split '; ' | Where-Object { $_ -match '^not simulated|^fight-sim matchup --pack' }) -join '; ')" }
    }
    $out = @{ Misses = @(); Within = @(); Unjudged = @(); Few = @() }
    foreach ($g in $groups.Values) {
        if ($g.Timed -lt $script:PackEngagements) { $out.Few += $g; continue }
        if ($g.SimWeight -lt $g.Timed) { $out.Unjudged += $g; continue }
        $live = $g.Live / $g.Timed; $sim = $g.Sim / $g.SimWeight
        $off = ($sim - $live) / $live
        $g.Line = [string]::Format($script:Invariant, 'clear seconds: live {0:0.0}, simulator {1:0.0}, {2:+0.0;-0.0} %', $live, $sim, $off * 100)
        if ([Math]::Abs($off) -gt $script:BarSeconds) { $out.Misses += $g } else { $out.Within += $g }
    }
    return $out
}

function Get-DoraRetreatMisses {
    <# The retreats whose pack the simulator gives under 5 % deaths, and the count of retreats with no simulated pack. Returns @{ Misses = @(rows); NotSimulated }. #>
    param([string] $Header, [string[]] $Rows, [string[]] $Batches)
    $out = @{ Misses = @(); NotSimulated = 0 }
    $parsed = @(if ($Rows.Count -gt 0) { ($Header + "`n" + ($Rows -join "`n")) | ConvertFrom-Csv })
    for ($i = 0; $i -lt $parsed.Count; $i++) {
        $r = $parsed[$i]
        $death = ConvertTo-DoraNumber $r.sim_pack_death_pct
        if ($null -eq $death) { $out.NotSimulated++; continue }
        if ($death -lt $script:SafePackDeathPct) { $out.Misses += @{ Batch = $Batches[$i]; Row = $r; Death = $death } }
    }
    return $out
}

function New-DoraMissesText {
    <# misses.md: the kinds one at a time against the bar, the packs' compositions on their clear seconds (report-only), and the retreats from packs the simulator rates safe. #>
    param($Joined, [string[]] $In)
    $kinds = $Joined.Files['kinds.csv']
    $packs = $Joined.Files['packs.csv']
    $retreats = $Joined.Files['retreats.csv']
    $md = [Collections.Generic.List[string]]::new()
    $md.Add('# Where Dora''s live play missed the simulator')
    $md.Add('')
    $md.Add("Joined by tools/dora-join.ps1 at $([datetime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ')) from $($In.Count) batch(es): $(($In | ForEach-Object { Split-Path -Leaf ([IO.Path]::GetFullPath($_)) }) -join ', ').")
    $md.Add("The bar (m6-plan.md D146, ruling 8): kinds with at least $($script:BarKills) kills live on a ground, alone or in packs; seconds a kill within $([int]($script:BarSeconds * 100)) % of live, damage taken a second within $([int]($script:BarDamage * 100)) %. One at a time as the measure's crowd column says (a file without it: on_her_max 0 or 1); live seconds a kill are its live_s_a_kill_strat, post-stratified on her bolts at each kill; live damage taken a second is its live_dmg_s, over all the kind's kills in contact, alone and in packs, with the spans it rests on named.")
    $md.Add('')
    $judged = if ($kinds.Header) { Get-DoraKindMisses -Header $kinds.Header -Rows $kinds.Rows -Batches $kinds.Batches } else { $null }
    $md.Add('## Misses, one at a time')
    $md.Add('')
    if ($null -eq $judged) { $md.Add('No kinds.csv in any batch.'); $md.Add('') }
    else {
        if ($judged.Missing.Count -gt 0) {
            $md.Add("kinds.csv holds no $($judged.Missing -join ', '): it was measured by an older tools/dora-measure.ps1, and the bar's figures that need them are not judged. Measure the runs again.")
            $md.Add('')
        }
        $rows = @($judged.Misses)
        if ($rows.Count -eq 0) { $md.Add('None.') }
        else {
            $md.Add('| Batch | Ground | Kind | Kills | Over the bar |')
            $md.Add('|---|---|---|---|---|')
            foreach ($g in $rows) { $md.Add("| $($g.Batch) | $($g.Ground) | $($g.Kind) | $($g.Kills) ($($g.Alone) alone) | $($g.Over -join '; ') |") }
        }
        $md.Add('')
        $within = @($judged.Within)
        $waits = @($judged.Unjudged)
        $md.Add("Within the bar: $($within.Count) kind(s)$(if ($within.Count -gt 0) { ': ' + (($within | ForEach-Object { "$($_.Kind) on $($_.Ground) ($($_.Batch), $($_.Kills) kills, $($_.Alone) alone$(if ($_.Spans.ContainsKey('live_dmg_spans')) { "; damage on $(Get-DoraSpanWords $_.Spans)" }))" }) -join '; ') }).")
        if ($waits.Count -gt 0) { $md.Add("Not judged in full: $(($waits | ForEach-Object { "$($_.Kind) on $($_.Ground) ($($_.Batch), $($_.Kills) kills, $($_.Alone) alone): $($_.Waits -join ', ')" }) -join '; ').") }
        $md.Add('')
    }
    $md.Add('## Packs, by the time to clear (report-only)')
    $md.Add('')
    $left = if ($null -ne $judged) { " ($($judged.Packs) group(s) of $($script:BarKills) kills or more)" } else { '' }
    $md.Add("The per-kill pack rows of kinds.csv$left are not judged: a kill in a pack is timed from her first cast at it, so the time she spends on the others is in it, and the simulator's seconds a kill are one creature alone.")
    $md.Add("Each composition with at least $($script:PackEngagements) engagements timed and cleared is judged instead on its clear seconds against fight-sim matchup --pack (packs.csv), within $([int]($script:BarSeconds * 100)) % of live; report-only, not yet the bar.")
    $md.Add('')
    if (-not $packs.Header) { $md.Add('No packs.csv in any batch.') }
    else {
        $p = Get-DoraPackMisses -Header $packs.Header -Rows $packs.Rows -Batches $packs.Batches
        if ($p.Misses.Count -eq 0) { $md.Add('Misses: none.') }
        else {
            $md.Add('| Batch | Ground | Composition | Engagements (timed, cleared) | Over |')
            $md.Add('|---|---|---|---|---|')
            foreach ($g in $p.Misses) { $md.Add("| $($g.Batch) | $($g.Ground) | $($g.Composition) | $($g.Engagements) ($($g.Timed)) | $($g.Line) |") }
        }
        $md.Add('')
        $md.Add("Within: $($p.Within.Count) composition(s)$(if ($p.Within.Count -gt 0) { ': ' + (($p.Within | ForEach-Object { "$($_.Composition) on $($_.Ground) ($($_.Batch), $($_.Timed) timed: $($_.Line))" }) -join '; ') }).")
        if ($p.Unjudged.Count -gt 0) { $md.Add("Not judged: $(($p.Unjudged | ForEach-Object { "$($_.Composition) on $($_.Ground) ($($_.Batch), $($_.Timed) timed): $($_.Why)" }) -join '; ').") }
        $md.Add("Under $($script:PackEngagements) engagements timed and cleared: $($p.Few.Count) composition(s).")
    }
    $md.Add('')
    $md.Add('## Retreats from packs the simulator rates safe')
    $md.Add('')
    $md.Add("A retreat whose pack the simulator gives under $($script:SafePackDeathPct.ToString('0', $script:Invariant)) % deaths (retreats.csv, sim_pack_death_pct).")
    $md.Add('')
    if (-not $retreats.Header) { $md.Add('No retreats.csv in any batch.') }
    else {
        $r = Get-DoraRetreatMisses -Header $retreats.Header -Rows $retreats.Rows -Batches $retreats.Batches
        if ($r.Misses.Count -eq 0) { $md.Add('None.') }
        else {
            $md.Add('| Batch | Ground | Time (UTC) | What | Health | Attackers | Simulator: dies, s to clear |')
            $md.Add('|---|---|---|---|---|---|---|')
            foreach ($m in $r.Misses) { $md.Add("| $($m.Batch) | $($m.Row.ground) | $($m.Row.time_utc) | $($m.Row.what) | $($m.Row.health_at) | $($m.Row.attackers) | $($m.Row.sim_pack_death_pct) %, $($m.Row.sim_pack_fight_s) s |") }
        }
        $md.Add('')
        $md.Add("Retreats with no simulated pack: $($r.NotSimulated) (their source column says why).")
    }
    if ($Joined.Notes.Count -gt 0) {
        $md.Add('')
        $md.Add('## Notes')
        $md.Add('')
        foreach ($n in $Joined.Notes) { $md.Add("- $n") }
    }
    return ($md -join "`n") + "`n"
}

Export-ModuleMember -Function Join-DoraMeasureFiles, Get-DoraKindMisses, Get-DoraRetreatMisses, New-DoraMissesText

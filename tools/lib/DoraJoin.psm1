# tools\dora-join.ps1's pure parts (docs/session.md section 221, "The join"): several batches' measure files joined into one set, and the misses against the bar. Reads and writes files only.

Set-StrictMode -Version Latest

$script:Invariant = [Globalization.CultureInfo]::InvariantCulture
$script:Files = @('grounds.csv', 'kinds.csv', 'retreats.csv')
# The bar (m6-plan.md D146, ruling 8; docs/rating.md section 8): kinds fought at least this many times live, seconds a kill within 10 % of live play, damage taken a second within 15 %.
$script:BarKills = 20
$script:BarSeconds = 0.10
$script:BarDamage = 0.15
# A retreat from a pack the simulator gives fewer deaths than this, in percent, is a miss: the pack was rated safe and she left it (docs/session.md section 221, "The join").
$script:SafePackDeathPct = 5.0
# The columns the bar reads. The measure writes sim_s_a_kill; the other three are not in its kinds.csv yet, and the bar waits on them by name.
$script:BarColumns = [ordered]@{ Seconds = @('live_s_a_kill', 'sim_s_a_kill'); Damage = @('live_dmg_s', 'sim_dmg_s_1') }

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

function Get-DoraKindMisses {
    <#
      The kinds against the bar: rows of the same batch, ground, kind and crowd (on_her_max 0 or 1: one at a time; 2 or more: packs) are summed, their figures weighted by the kills. A group of at least
      20 kills is a miss when live seconds a kill differ from the simulator's by more than 10 % of live, or live damage taken a second by more than 15 %. Returns @{ Misses; Within; Unjudged; Missing },
      where Missing names the bar's columns the header lacks.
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
        $crowd = if ($null -ne $on -and $on -ge 2) { 'packs' } else { 'one at a time' }
        $key = "$($Batches[$i])|$($r.ground)|$($r.kind)|$crowd"
        if (-not $groups.Contains($key)) { $groups[$key] = @{ Batch = $Batches[$i]; Ground = $r.ground; Kind = $r.kind; Crowd = $crowd; Kills = 0; Sums = @{}; Weights = @{} } }
        $g = $groups[$key]
        $g.Kills += $kills
        foreach ($c in @($script:BarColumns.Values | ForEach-Object { $_ })) {
            if ($columns -notcontains $c) { continue }
            $v = ConvertTo-DoraNumber $r.$c
            if ($null -eq $v) { continue }
            $g.Sums[$c] = [double]($g.Sums[$c]) + $v * $kills
            $g.Weights[$c] = [double]($g.Weights[$c]) + $kills
        }
    }
    $out = @{ Misses = @(); Within = @(); Unjudged = @(); Missing = $missing }
    foreach ($g in $groups.Values) {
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
            $g.Judged += $line
            if ([Math]::Abs($off) -gt $bar) { $g.Over += $line }
        }
        if ($g.Over.Count -gt 0) { $out.Misses += $g }
        elseif ($g.Judged.Count -gt 0 -and $g.Waits.Count -eq 0) { $out.Within += $g }
        else { $out.Unjudged += $g }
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
    <# misses.md: the kinds against the bar, split one at a time and packs, and the retreats from packs the simulator rates safe. #>
    param($Joined, [string[]] $In)
    $kinds = $Joined.Files['kinds.csv']
    $retreats = $Joined.Files['retreats.csv']
    $md = [Collections.Generic.List[string]]::new()
    $md.Add('# Where Dora''s live play missed the simulator')
    $md.Add('')
    $md.Add("Joined by tools/dora-join.ps1 at $([datetime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ')) from $($In.Count) batch(es): $(($In | ForEach-Object { Split-Path -Leaf ([IO.Path]::GetFullPath($_)) }) -join ', ').")
    $md.Add("The bar (m6-plan.md D146, ruling 8): kinds with at least $($script:BarKills) kills live; seconds a kill within $([int]($script:BarSeconds * 100)) % of live, damage taken a second within $([int]($script:BarDamage * 100)) %. One at a time: on_her_max 0 or 1; packs: 2 or more.")
    $md.Add('')
    $judged = if ($kinds.Header) { Get-DoraKindMisses -Header $kinds.Header -Rows $kinds.Rows -Batches $kinds.Batches } else { $null }
    if ($null -eq $judged) { $md.Add('No kinds.csv in any batch.') }
    else {
        if ($judged.Missing.Count -gt 0) {
            $md.Add("TODO(dora-measure-kind-bar): kinds.csv holds no $($judged.Missing -join ', '): the bar's figures that need them are not judged.")
            $md.Add('')
        }
        foreach ($crowd in 'one at a time', 'packs') {
            $md.Add("## Misses, $crowd")
            $md.Add('')
            $rows = @($judged.Misses | Where-Object { $_.Crowd -eq $crowd })
            if ($rows.Count -eq 0) { $md.Add('None.') }
            else {
                $md.Add('| Batch | Ground | Kind | Kills | Over the bar |')
                $md.Add('|---|---|---|---|---|')
                foreach ($g in $rows) { $md.Add("| $($g.Batch) | $($g.Ground) | $($g.Kind) | $($g.Kills) | $($g.Over -join '; ') |") }
            }
            $md.Add('')
            $within = @($judged.Within | Where-Object { $_.Crowd -eq $crowd })
            $waits = @($judged.Unjudged | Where-Object { $_.Crowd -eq $crowd })
            $md.Add("Within the bar: $($within.Count) kind(s)$(if ($within.Count -gt 0) { ': ' + (($within | ForEach-Object { "$($_.Kind) on $($_.Ground) ($($_.Batch), $($_.Kills) kills)" }) -join '; ') }).")
            if ($waits.Count -gt 0) { $md.Add("Not judged in full: $(($waits | ForEach-Object { "$($_.Kind) on $($_.Ground) ($($_.Batch), $($_.Kills) kills): $($_.Waits -join ', ')" }) -join '; ').") }
            $md.Add('')
        }
    }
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

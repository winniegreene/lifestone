# tools\dora-measure.ps1's pure parts (docs/session.md section 221): one Dora run's rows for grounds.csv, kinds.csv and retreats.csv, read from the run folder's logs, with the simulator's columns from
# its printed tables. The simulator and the database are reached only through the scriptblocks the caller gives.

Set-StrictMode -Version Latest

$script:Invariant = [Globalization.CultureInfo]::InvariantCulture
$script:GroundsHeader = 'ground,rated_xp_h,your_rated_xp_h,kills,xp_gained,fight_s,wall_s,live_xp_h_fight,live_xp_h_wall,damage_taken,live_dmg_s,deaths,retreats,town_trips,ended,why_ended,source'
$script:KindsHeader = 'ground,kind,kills,live_casts_a_kill,sim_casts_a_kill,sim_s_a_kill,sim_xp_h_1,sim_death_1_pct,on_her_max,source'
$script:RetreatsHeader = 'ground,time_utc,what,health_at,attackers,incoming_s,heal_s,sim_pack_death_pct,sim_pack_fight_s,source'
# The kinds with at least this many kills get the simulator's columns: the Mac prompt's step 6b.
$script:SimKillFloor = 3
# The log before a retreat or a kill that is read for the creatures on her: the Mac prompt's step 6c.
$script:WindowSeconds = 30

function Get-DoraMeasureHeaders { return @{ Grounds = $script:GroundsHeader; Kinds = $script:KindsHeader; Retreats = $script:RetreatsHeader } }

function ConvertFrom-DoraTime([string] $Text) {
    $at = [datetime]::MinValue
    if ([datetime]::TryParse($Text, $script:Invariant, [Globalization.DateTimeStyles]'AdjustToUniversal, AssumeUniversal', [ref] $at)) { return $at }
    return $null
}

function Format-DoraNumber($Value, [string] $Format = '0') { if ($null -eq $Value) { return '' } return ([double]$Value).ToString($Format, $script:Invariant) }

function Read-DoraGameLog {
    <# The game's log lines as @{ At (UTC); Level; Category; Text }, in time order. A line with no stamp is kept with the stamp before it. #>
    param([string[]] $Lines)
    $out = [System.Collections.Generic.List[object]]::new()
    $last = [datetime]::MinValue
    foreach ($line in $Lines) {
        if ($line -match '^(\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(?:\.\d+)?Z) (\w+)\s+\[([^\]]+)\] (.*)$') {
            $last = ConvertFrom-DoraTime $Matches[1]
            $out.Add(@{ At = $last; Level = $Matches[2]; Category = $Matches[3]; Text = $Matches[4] })
        }
        elseif ($line.Trim() -and $out.Count -gt 0) { $out.Add(@{ At = $last; Level = ''; Category = ''; Text = $line.Trim() }) }
    }
    return @($out | Sort-Object { $_.At })
}

function Read-DoraOrderLines {
    <# The order's reports in order-console.txt ('[order] <at> <state>:<name> level= ground=: <detail>') as @{ At; State; Name; Detail }. #>
    param([string[]] $Lines)
    return @($Lines | ForEach-Object {
            if ($_ -match '^\[order\] (?<at>.+?) (?<state>[a-z]+):(?<name>\S+) level=\S* ground=\S*: (?<detail>.*)$') {
                @{ At = (ConvertFrom-DoraTime $Matches.at); State = $Matches.state; Name = $Matches.name; Detail = $Matches.detail }
            }
        })
}

function Get-DoraKindOf {
    <# The creature a death message names: the longest of -Names it holds (the names the log quotes as 'Name' 0x<guid>), else the message itself. #>
    param([string] $Text, [string[]] $Names)
    $best = ''
    foreach ($n in $Names) { if ($n.Length -gt $best.Length -and $Text.IndexOf($n, [StringComparison]::OrdinalIgnoreCase) -ge 0) { $best = $n } }
    if ($best) { return $best }
    return $Text
}

function Read-DoraRun {
    <#
      One run folder of tools/dora.ps1 (cache/dora/<tag>): dora.log, order-console.txt and game-logs/lifestone*.log. Returns what the rows are made from: the ground, the hunt's window (from the game log's
      first 'lease-armed:' or 'lease on:' line to its last 'lease end:' line, else to the log's end), the order's end, the fights, kills, retreats, deaths, trips and the rating's lines.
    #>
    param([string] $Run)
    $tag = Split-Path -Leaf $Run
    $doraLog = @(Get-Content -LiteralPath (Join-Path $Run 'dora.log') -ErrorAction SilentlyContinue)
    $start = [string](@($doraLog | Where-Object { $_ -match '\[dora\] start tag=' }) | Select-Object -First 1)
    $ground = if ($start -match 'test=hunt (\S+) ') { $Matches[1] } else { '' }
    $orders = @(Read-DoraOrderLines @(Get-Content -LiteralPath (Join-Path $Run 'order-console.txt') -ErrorAction SilentlyContinue))
    $files = @(Get-ChildItem -LiteralPath (Join-Path $Run 'game-logs') -Filter 'lifestone*.log' -File -ErrorAction SilentlyContinue | Sort-Object Name)
    $game = @(Read-DoraGameLog @($files | ForEach-Object { Get-Content -LiteralPath $_.FullName }))
    # The slot's log rotates, so game-logs also holds the run before this one (lifestone.1.log): only the lines from this run's start on are its own.
    $begun = if ($start -match '^(\S+Z) \[dora\] start') { ConvertFrom-DoraTime $Matches[1] } else { $null }
    if ($null -ne $begun) { $game = @($game | Where-Object { $_.At -ge $begun }) }
    $info = @{ Tag = $tag; Ground = $ground; Orders = $orders; Game = $game; From = $null; To = $null; Landblock = ''; LeaseEnd = '' }
    if ($game.Count -eq 0) { return $info }
    $armed = @($game | Where-Object { $_.Text -match 'lease-armed:|lease on:' })
    $ended = @($game | Where-Object { $_.Text -match 'lease end:' })
    $info.From = if ($armed.Count -gt 0) { $armed[0].At } else { $game[0].At }
    $info.To = if ($ended.Count -gt 0) { $ended[-1].At } else { $game[-1].At }
    # The fight's own closing line (its xp_gained and damage_taken) is written just after the lease's end, before the fight state is left: the window runs to that state change.
    $left = @($game | Where-Object { $_.At -ge $info.To -and $_.Text -match '^autopilot state fight -> ' }) | Select-Object -First 1
    if ($ended.Count -gt 0 -and $left) { $info.To = $left.At }
    $info.LeaseEnd = if ($ended.Count -gt 0) { $ended[-1].Text } else { '' }
    $place = @($game | Where-Object { $_.Text -match 'stands in its landblock 0x([0-9A-Fa-f]{4})' } | Select-Object -First 1)
    if ($place.Count -gt 0 -and $place[0].Text -match 'stands in its landblock 0x([0-9A-Fa-f]{4})') { $info.Landblock = $Matches[1].ToUpperInvariant() }
    return $info
}

function Get-DoraHuntLines($Run) { return @($Run.Game | Where-Object { $null -ne $Run.From -and $_.At -ge $Run.From -and $_.At -le $Run.To }) }

function Get-DoraNamesSeen($Run) {
    $names = @{}
    foreach ($l in $Run.Game) { foreach ($m in [regex]::Matches($l.Text, "'([^']{2,60})' 0x[0-9A-Fa-f]{8}")) { $n = $m.Groups[1].Value; if ($n -notmatch '^Corpse of ') { $names[$n] = $true } } }
    return @($names.Keys)
}

function Get-DoraAttackersBefore {
    <# The most attackers read on her ('<n> attacker(s)', the losing race's words) in the window before -At, 0 when no attack on her was measured in it. #>
    param($Lines, [datetime] $At)
    $most = 0
    foreach ($l in $Lines) {
        if ($l.At -lt $At.AddSeconds(-$script:WindowSeconds) -or $l.At -gt $At) { continue }
        foreach ($m in [regex]::Matches($l.Text, '(\d+) attacker\(s\)')) { $most = [Math]::Max($most, [int]$m.Groups[1].Value) }
    }
    return $most
}

function Get-DoraGroundRow {
    <# The grounds.csv row of a run read by Read-DoraRun, as an ordered table of the header's columns. #>
    param($Run)
    $hunt = Get-DoraHuntLines $Run
    $row = [ordered]@{}
    foreach ($c in ($script:GroundsHeader -split ',')) { $row[$c] = '' }
    $row.ground = $Run.Ground
    $rated = @($Run.Game | Where-Object { $_.Text -match "^rating-pick: ground=$([regex]::Escape($Run.Ground)) xp_h=(\d+)" } | ForEach-Object { $null = $_.Text -match 'xp_h=(\d+)'; $Matches[1] })
    if ($rated.Count -gt 0) { $row.rated_xp_h = $rated[0]; $row.your_rated_xp_h = $rated[-1] }
    $xp = 0L; $taken = 0L
    foreach ($l in $hunt) {
        if ($l.Text -notmatch 'station den-fight ended') { continue }
        if ($l.Text -match '(?:^|\s)xp_gained=(\d+)') { $xp += [long]$Matches[1] }
        if ($l.Text -match '(?:^|\s)damage_taken=(\d+)') { $taken += [long]$Matches[1] }
    }
    $row.xp_gained = "$xp"; $row.damage_taken = "$taken"
    $last = @($Run.Orders) | Select-Object -Last 1
    $fight = 0.0
    if ($last -and $last.State -ne 'running') {
        $row.ended = $last.State
        $row.why_ended = if ($last.Name -match "^hunt:$([regex]::Escape($Run.Ground)):(.+)$") { $Matches[1] } else { $last.Name }
        # The counts are the game log's lease-end line's ('lease end: done:hunt:<ground>:minutes: ... (kills=50, fight_s=1259)'); the order's own lines word them without '='.
        $counted = if ($Run.LeaseEnd) { $Run.LeaseEnd } else { $last.Detail }
        if ($counted -match 'kills=(\d+)') { $row.kills = $Matches[1] }
        if ($counted -match 'fight_s=(\d+(?:\.\d+)?)') { $row.fight_s = $Matches[1]; $fight = [double]$Matches[1] }
    }
    else { $row.ended = 'none'; $row.why_ended = 'the order has no end in order-console.txt' }
    $armedOrder = @($Run.Orders | Where-Object { $_.State -eq 'running' -and ($_.Name -like 'lease-armed:*' -or $_.Name -like 'lease-on:*') }) | Select-Object -First 1 # live order-console.txt writes only 'running:lease-on:' (2026-12-02)
    $wall = $null
    if ($armedOrder -and $last -and $null -ne $armedOrder.At -and $null -ne $last.At) { $wall = ($last.At - $armedOrder.At).TotalSeconds }
    if ($null -ne $wall) { $row.wall_s = Format-DoraNumber $wall }
    if ($fight -gt 0) { $row.live_xp_h_fight = Format-DoraNumber ($xp / $fight * 3600); $row.live_dmg_s = Format-DoraNumber ($taken / $fight) '0.00' }
    if ($null -ne $wall -and $wall -gt 0) { $row.live_xp_h_wall = Format-DoraNumber ($xp / $wall * 3600) }
    $row.deaths = "$(@($hunt | Where-Object { $_.Text -match '^autopilot death: a death the autopilot did not script' }).Count)"
    $row.retreats = "$(@($hunt | Where-Object { $_.Text -match '^retreat: taken (for mana )?from ' }).Count)"
    $trips = 0; $state = ''
    foreach ($l in $hunt) {
        if ($l.Text -match '^autopilot (\S+): station \S+ starts') { if ($Matches[1] -eq 'trip' -and $state -ne 'trip') { $trips++ }; $state = $Matches[1] }
    }
    $row.town_trips = "$trips"
    $row.source = "tag $($Run.Tag); order-console.txt's last [order] line (the end), the game log's lease-end line (kills, fight_s), its lease-armed line to its last (wall_s); game-logs: den-fight ended lines (xp_gained, damage_taken), 'autopilot death: a death the autopilot did not script', 'retreat: taken', trip-state station starts, rating-pick: ground= lines; hunt $(if ($Run.From) { $Run.From.ToString('HH:mm:ss', $script:Invariant) }) to $(if ($Run.To) { $Run.To.ToString('HH:mm:ss', $script:Invariant) }) UTC"
    return $row
}

function Get-DoraKills {
    <# The hunt's kills: @{ At; Kind; Casts (or $null) } from the lines 'kill N: casts=C (<death message>)' and 'kill N: <death message>'. #>
    param($Run)
    $names = Get-DoraNamesSeen $Run
    return @(Get-DoraHuntLines $Run | ForEach-Object {
            if ($_.Text -match '^kill \d+: casts=(\d+) \((.*)\)$') { @{ At = $_.At; Kind = (Get-DoraKindOf $Matches[2] $names); Casts = [int]$Matches[1] } }
            elseif ($_.Text -match '^kill \d+: (.+)$') { @{ At = $_.At; Kind = (Get-DoraKindOf $Matches[1] $names); Casts = $null } }
        })
}

function Read-FightSimMatchup {
    <#
      The columns from 'fight-sim matchup <creature> --her Dora': @{ Wcid; Spell; CastsAKill; SAKill; XpH1; Death1 }, or @{ Ambiguous = @(ids) } when the name fits several weenies. Her spell is the
      client's war pick (the line 'her bolt here: <spell>, the client's war pick'), else the table's first row; the xp and the death are the 'ALL IN WITH HER HEALS' table's '1 on her' row.
    #>
    param([string] $Text)
    $lines = @($Text -split "`r?`n")
    if ($Text -match 'fits \d+ creature weenies') { return @{ Ambiguous = @($lines | Where-Object { $_ -match '^\s+(\d+)\s+level\s' } | ForEach-Object { $null = $_ -match '^\s+(\d+)'; $Matches[1] }) } }
    $sim = @{ Wcid = ''; Spell = ''; CastsAKill = ''; SAKill = ''; XpH1 = ''; Death1 = ''; Ambiguous = @() }
    if ($Text -match 'AGAINST .+ \(weenie (\d+),') { $sim.Wcid = $Matches[1] }
    $pick = if ($Text -match "her bolt here: (.+?), the client's war pick") { $Matches[1] } else { '' }
    $rows = @($lines | Where-Object { $_ -match '^\s+(?<name>.+?)\s+\d+ %\s+[\d.]+ %\s+\S+\s+\S+\s+\S+\s+[\d.]+ %\s+\S+\s+\S+\s+(?<casts>[\d.]+) \(90% <=\s*\d+\)\s+(?<s>[\d.]+)\s' } | ForEach-Object {
            $null = $_ -match '^\s+(?<name>.+?)\s+\d+ %\s+[\d.]+ %\s+\S+\s+\S+\s+\S+\s+[\d.]+ %\s+\S+\s+\S+\s+(?<casts>[\d.]+) \(90% <=\s*\d+\)\s+(?<s>[\d.]+)\s'
            @{ Name = $Matches.name; Casts = $Matches.casts; S = $Matches.s }
        })
    $row = @($rows | Where-Object { $_.Name -eq $pick }) + @($rows) | Select-Object -First 1
    if ($row) { $sim.Spell = $row.Name; $sim.CastsAKill = $row.Casts; $sim.SAKill = $row.S }
    $allIn = -1
    for ($i = 0; $i -lt $lines.Count; $i++) { if ($lines[$i] -like 'ALL IN WITH HER HEALS*') { $allIn = $i; break } }
    if ($allIn -ge 0) {
        for ($i = $allIn + 1; $i -lt $lines.Count; $i++) {
            if ($lines[$i] -match '^\s+1 on her\s+\S+\s+\S+\s+\S+\s+\S+\s+\S+\s+([\d.]+)\s+([\d.]+) %') { $sim.XpH1 = $Matches[1]; $sim.Death1 = $Matches[2]; break }
        }
    }
    return $sim
}

function Read-FightSimPack {
    <# 'she dies' and 's to clear' of the 'WITH HER HEALS' row '<n> at once' of 'fight-sim matchup --pack': @{ Death; FightS }, empty strings when the row is not there. #>
    param([string] $Text, [int] $Count)
    foreach ($line in ($Text -split "`r?`n")) {
        if ($line -match "^\s+$Count at once\s+([\d.]+) %\s+[\d.]+ %\s+[\d.]+ %\s+\S+\s+\S+\s+\S+\s+\S+\s+([\d.]+)") { return @{ Death = $Matches[1]; FightS = $Matches[2] } }
    }
    return @{ Death = ''; FightS = '' }
}

function Resolve-DoraKind {
    <#
      A kind's simulator read: @{ Wcid; Sim; Why }. A name that fits several weenies takes the one placed in the run's landblock (-PlacedOf returns '<wcid> <count>' rows of the read-only SELECT on
      ace_world.landblock_instance), the most placed when several are. -Sim runs fight-sim with the arguments given and returns its text.
    #>
    param([string] $Kind, [scriptblock] $Sim, [scriptblock] $PlacedOf, [string] $Landblock)
    $text = [string](& $Sim @('matchup', $Kind, '--her', 'Dora'))
    $read = Read-FightSimMatchup $text
    $how = "fight-sim matchup '$Kind' --her Dora"
    if (@($read.Ambiguous).Count -gt 0) {
        $ids = @($read.Ambiguous)
        if (-not $Landblock) { return @{ Wcid = ''; Sim = $null; Why = "not simulated: $Kind fits $($ids -join ', '), and the log names no landblock she started in" } }
        $placed = @(& $PlacedOf $Landblock $ids | ForEach-Object { $p = @("$_".Trim() -split '\s+'); if ($p.Count -ge 2 -and $p[0] -match '^\d+$') { @{ Wcid = $p[0]; Count = [int]$p[1] } } } | Sort-Object { -$_.Count })
        if ($placed.Count -eq 0) { return @{ Wcid = ''; Sim = $null; Why = "not simulated: $Kind fits $($ids -join ', '), none placed in 0x$Landblock" } }
        $wcid = $placed[0].Wcid
        $read = Read-FightSimMatchup ([string](& $Sim @('matchup', $wcid, '--her', 'Dora')))
        $how = "fight-sim matchup $wcid --her Dora ($Kind fits $($ids -join ', '); landblock_instance in 0x$Landblock places $(($placed | ForEach-Object { "$($_.Wcid) x$($_.Count)" }) -join ', '))"
    }
    if (-not $read.Wcid) { return @{ Wcid = ''; Sim = $null; Why = "not simulated: $how printed no matchup: $((@($text -split "`r?`n" | Where-Object { $_.Trim() }) | Select-Object -First 1))" } }
    return @{ Wcid = $read.Wcid; Sim = $read; Why = $how }
}

function Get-DoraKindRows {
    <# The kinds.csv rows of a run: one a creature kind she killed in the hunt. #>
    param($Run, [scriptblock] $Sim, [scriptblock] $PlacedOf)
    $kills = @(Get-DoraKills $Run)
    $hunt = Get-DoraHuntLines $Run
    $rows = @()
    foreach ($group in ($kills | Group-Object { $_.Kind } | Sort-Object { -$_.Count }, Name)) {
        $row = [ordered]@{}
        foreach ($c in ($script:KindsHeader -split ',')) { $row[$c] = '' }
        $row.ground = $Run.Ground; $row.kind = $group.Name; $row.kills = "$($group.Count)"
        $casts = @($group.Group | Where-Object { $null -ne $_.Casts } | ForEach-Object { $_.Casts })
        if ($casts.Count -gt 0) { $row.live_casts_a_kill = Format-DoraNumber (($casts | Measure-Object -Average).Average) '0.00' }
        $row.on_her_max = "$((@($group.Group | ForEach-Object { Get-DoraAttackersBefore $hunt $_.At }) | Measure-Object -Maximum).Maximum)"
        $source = "tag $($Run.Tag); the kill lines (casts a kill counts her casts at the creature that died, so it means most in one-at-a-time fights: on_her_max 1 or 0); on_her_max: the most '<n> attacker(s)' read in the $($script:WindowSeconds) s before each kill, 0 when no attack on her was measured"
        if ($group.Count -lt $script:SimKillFloor) { $source += "; not simulated ($($group.Count) kills)" }
        else {
            $r = Resolve-DoraKind -Kind $group.Name -Sim $Sim -PlacedOf $PlacedOf -Landblock $Run.Landblock
            if ($r.Sim) {
                $row.kind = "$($group.Name) ($($r.Wcid))"
                $row.sim_casts_a_kill = $r.Sim.CastsAKill; $row.sim_s_a_kill = $r.Sim.SAKill; $row.sim_xp_h_1 = $r.Sim.XpH1; $row.sim_death_1_pct = $r.Sim.Death1
                $source += "; $($r.Why), $($r.Sim.Spell); xp_h_1 is killing alone (M xp/h), not a ground's rate"
            }
            else { $source += "; $($r.Why)" }
        }
        $row.source = $source
        $rows += $row
    }
    return $rows
}

function Get-DoraRetreatRows {
    <# The retreats.csv rows of a run: one a retreat ('retreat: taken from', 'retreat: taken for mana from') or death in the hunt, with the simulator's pack when every kind named on her resolves. #>
    param($Run, [scriptblock] $Sim, [scriptblock] $PlacedOf)
    $hunt = Get-DoraHuntLines $Run
    $rows = @()
    foreach ($l in $hunt) {
        $isRetreat = $l.Text -match '^retreat: taken (for mana )?from '
        $isDeath = $l.Text -match '^autopilot death: a death the autopilot did not script'
        if (-not ($isRetreat -or $isDeath)) { continue }
        $row = [ordered]@{}
        foreach ($c in ($script:RetreatsHeader -split ',')) { $row[$c] = '' }
        $row.ground = $Run.Ground
        $row.time_utc = $l.At.ToString('yyyy-MM-ddTHH:mm:ssZ', $script:Invariant)
        $row.what = if ($isDeath) { 'death' } elseif ($l.Text -match 'for mana') { 'retreat (mana)' } elseif ($l.Text -match 'this ground; ([a-z][a-z-]*)') { "retreat ($($Matches[1]))" } else { 'retreat' }
        $before = @($hunt | Where-Object { $_.At -ge $l.At.AddSeconds(-$script:WindowSeconds) -and $_.At -le $l.At })
        $text = $l.Text
        $max = ''
        foreach ($b in $before) { if ($b.Text -match 'health \d+/(\d+)') { $max = $Matches[1] } }
        if ($text -match 'her health (\d+)') { $row.health_at = if ($max) { "$($Matches[1])/$max" } else { $Matches[1] } }
        if ($text -match 'the incoming ([\d.]+)/s') { $row.incoming_s = $Matches[1] }
        if ($text -match 'the heal she (?:can|could) sustain, ([\d.]+)/s') { $row.heal_s = $Matches[1] }
        $count = if ($text -match '(\d+) attacker\(s\)') { [int]$Matches[1] } else { Get-DoraAttackersBefore $hunt $l.At }
        $kinds = @{}
        foreach ($b in $before) {
            if ($b.Text -match '^loot:') { continue }
            foreach ($m in [regex]::Matches($b.Text, "'([^']{2,60})' 0x([0-9A-Fa-f]{8})")) {
                $n = $m.Groups[1].Value
                if ($n -match '^Corpse of ') { continue }
                if (-not $kinds.ContainsKey($n)) { $kinds[$n] = @{} }
                $kinds[$n][$m.Groups[2].Value.ToUpperInvariant()] = $true
            }
        }
        $named = @($kinds.Keys | Sort-Object | ForEach-Object { @{ Name = $_; Count = $kinds[$_].Count } })
        $namedWords = ($named | ForEach-Object { '{0} x{1}' -f $_.Name, $_.Count }) -join ', '
        $row.attackers = if ($named.Count -gt 0) { "$count on her; named in the $($script:WindowSeconds) s before: $namedWords" } else { "$count on her" }
        $source = "tag $($Run.Tag); the line at $($l.At.ToString('HH:mm:ss', $script:Invariant)) UTC and the $($script:WindowSeconds) s before it"
        $total = ($named | ForEach-Object { $_.Count } | Measure-Object -Sum).Sum
        if ($count -lt 1 -or $named.Count -eq 0) { $source += '; not simulated: no creature read on her' }
        elseif ($total -ne $count) { $source += "; not simulated: the log names $total creature(s) and $count on her" }
        else {
            $pack = @(); $why = ''
            foreach ($k in $named) {
                $r = Resolve-DoraKind -Kind $k.Name -Sim $Sim -PlacedOf $PlacedOf -Landblock $Run.Landblock
                if (-not $r.Sim) { $why = "$($k.Name): $($r.Why)"; break }
                $pack += "$($r.Wcid)x$($k.Count)"
            }
            if ($why) { $source += "; not simulated: $why" }
            else {
                $read = Read-FightSimPack ([string](& $Sim @('matchup', '--pack', ($pack -join ','), '--her', 'Dora'))) $count
                $row.sim_pack_death_pct = $read.Death; $row.sim_pack_fight_s = $read.FightS
                $source += "; fight-sim matchup --pack $($pack -join ',') --her Dora, WITH HER HEALS row $count at once"
            }
        }
        $row.source = $source
        $rows += $row
    }
    return $rows
}

function Get-DoraTripLines {
    <# Each trip's first station line in the hunt and the line before it, for the notes: a trip from the ground is a finding. #>
    param($Run)
    $hunt = @(Get-DoraHuntLines $Run)
    $out = @(); $state = ''
    for ($i = 0; $i -lt $hunt.Count; $i++) {
        if ($hunt[$i].Text -match '^autopilot (\S+): station \S+ starts') {
            if ($Matches[1] -eq 'trip' -and $state -ne 'trip') { $out += @(if ($i -gt 0) { $hunt[$i - 1] }) + $hunt[$i] }
            $state = $Matches[1]
        }
    }
    return $out
}

function ConvertTo-DoraCsvLine {
    param($Row)
    return (@($Row.Values | ForEach-Object { $v = [string]$_; if ($v -match '[",\r\n]') { '"' + $v.Replace('"', '""') + '"' } else { $v } }) -join ',')
}

function Add-DoraCsvRows {
    <# Appends rows to a CSV, writing the header first when the file is new. A file whose first line is another header is refused by name. #>
    param([string] $Path, [string] $Header, $Rows)
    if (Test-Path -LiteralPath $Path) {
        $first = [string](Get-Content -LiteralPath $Path -TotalCount 1)
        if ($first -ne $Header) { throw "$Path starts with another header: '$first' (this tool writes '$Header')" }
    }
    else { [IO.File]::WriteAllText($Path, "$Header`n", [Text.UTF8Encoding]::new($false)) }
    $text = (@($Rows | ForEach-Object { ConvertTo-DoraCsvLine $_ }) -join "`n")
    if ($text) { [IO.File]::AppendAllText($Path, "$text`n", [Text.UTF8Encoding]::new($false)) }
}

Export-ModuleMember -Function Get-DoraMeasureHeaders, Read-DoraGameLog, Read-DoraOrderLines, Get-DoraKindOf, Read-DoraRun, Get-DoraGroundRow, Get-DoraKills, Read-FightSimMatchup, Read-FightSimPack, Resolve-DoraKind, Get-DoraKindRows, Get-DoraRetreatRows, Get-DoraTripLines, ConvertTo-DoraCsvLine, Add-DoraCsvRows

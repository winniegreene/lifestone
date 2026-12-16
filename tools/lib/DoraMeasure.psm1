# tools\dora-measure.ps1's pure parts (docs/session.md section 221): one Dora run's rows for grounds.csv, kinds.csv, packs.csv and retreats.csv, read from the run folder's logs, with the simulator's columns from
# its printed tables. The simulator and the database are reached only through the scriptblocks the caller gives.

Set-StrictMode -Version Latest

$script:Invariant = [Globalization.CultureInfo]::InvariantCulture
$script:GroundsHeader = 'ground,rated_xp_h,your_rated_xp_h,kills,xp_gained,fight_s,wall_s,live_xp_h_fight,live_xp_h_wall,damage_taken,live_dmg_s,deaths,retreats,town_trips,ended,why_ended,source'
$script:KindsHeader = 'ground,kind,crowd,kills,live_casts_a_kill,live_bolts_a_kill,sim_casts_a_kill,sim_s_a_kill,sim_xp_h_1,sim_death_1_pct,on_her_max,timed_kills,live_s_a_kill,live_s_a_kill_strat,live_open_m,live_hands_wait_s,live_send_wait_s,live_cast_overhead_s,her_spell,sim_spell,sim_s_a_kill_her_spell,sim_s_a_kill_all_in,live_dmg_s,sim_dmg_s_1,live_dmg_spans,live_dmg_left_out,live_dmg_s_alone,sim_dmg_s_1_alone,live_dmg_spans_alone,sim_s_a_kill_healed,sim_casts_a_kill_healed,source'
$script:RetreatsHeader = 'ground,time_utc,what,health_at,attackers,incoming_s,heal_s,sim_pack_death_pct,sim_pack_fight_s,source'
$script:PacksHeader = 'ground,composition,pack,engagements,cleared,retreats,deaths,timed_clears,live_clear_s_mean,live_clear_s_median,live_dmg_a_pack,live_open_m,live_hands_wait_s,live_send_wait_s,live_cast_overhead_s,live_switch_s,live_switch_degrees,live_start_health,live_start_stamina,live_start_mana,sim_clear_s,sim_death_pct,source'
# The kinds with at least this many kills get the simulator's columns: the Mac prompt's step 6b.
$script:SimKillFloor = 3
# The log before a retreat or a kill that is read for the creatures on her: the Mac prompt's step 6c.
$script:WindowSeconds = 30
# The lines that say the fight had nothing in reach to fight, which end an engagement (docs/session.md section 221, "Packs"). The loot step opens a corpse only when the fight has no target in reach
# (its put-off line: 'retried when the fight has no target and nothing is in the way'); a walk for any purpose but self-defence says no creature of the ground is in range or has a clear line; a rest
# comes before the next pull; then a fight station's end, a retreat and a death. What the level-60 runs show of this rule is in that section.
$script:LullPattern = '^loot: 0x[0-9A-Fa-f]{8} holds |^walking: purpose=(?!self-defence)|^rest: |station den-fight ended|^retreat: taken (?:for mana )?from |^autopilot death: a death the autopilot did not script'
$script:CastPattern = '^fight (?:bolt|opener|harm|drain|stamina drain): try \d+ .+? \(\d+\) at 0x([0-9A-Fa-f]{8})'
# The fight's decision before a cast: '[fight] decide: <spell> on <name> 0x<guid> (health <...>, <m> m ...) | ... | mage health h/H, mana m/M, stamina s/S | ...' (FightScenario's picker). Live,
# its try line follows within milliseconds (the level-40 Chasm run, 18:39:22.239 and .240); a decision more than this many seconds before the cast is not its decision.
$script:DecidePattern = '^decide: .+? on .+? 0x([0-9A-Fa-f]{8}) \(health [^,)]+, ([\d.]+) m'
$script:DecideSeconds = 2.0
# The emergency's first cast at a creature has no decide line; its potion check comes just before it (FightScenario.Hunt.cs: 'emergency: potion: none drunk at health h of H (n missing), mana m, ...'
# or 'emergency: potion: check before: ... at health h of H (n missing: ...), mana m, ...'), 2 ms before the drain at 17:36:07.177 in the level-40 Pyreal Repository run.
$script:PotionPattern = '^emergency: potion: .*?\bat health (\d+) of (\d+) \(\d+ missing[^)]*\), mana (\d+)'
# The vitals policy's line at each decision ('vitals policy: <move> (...): health h/H stamina s/S mana m/M; ...'): the emergency's start takes its stamina, which the potion line does not give, from
# the latest such line at most WindowSeconds before.
$script:PolicyPattern = '^vitals policy: [^|]*?\bhealth (\d+)/(\d+) stamina (\d+)/(\d+) mana (\d+)/(\d+)'
# A fight station's start (AutopilotScenario's station line): each makes a new FightScenario, whose line in hand starts on fire (FightScenario.Element.cs, _boltElement) until its start line says otherwise.
$script:FightStartPattern = '^autopilot fight: station \S+ starts'
# The simulator of an older checkout refuses an option it does not know (Program.cs: 'unknown option <name>', on stderr, which the measure's caller reads).
$script:UnknownOption = 'unknown option (--[a-z-]+)'
# The lines that follow her try line and belong to that cast are read until her next try line or this many seconds: a cast's in-flight line follows its landing, 3.72 s after the try at the
# longest of the level-40 Chasm run's lines read for it (18:39:06.8 to 18:39:10.541, 'landed after 1 tries (Flame Bolt V, level 5, 3.72 s').
$script:CastEndSeconds = 15.0
# A projectile's release: the session's 'CastSpell (Automation) Confirmed: Cast spell=<id> target=0x<guid>: projectile 0x<guid> created' line. An opener, Harm Other or a drain has no such line.
$script:ReleasePattern = 'CastSpell \(Automation\) Confirmed: Cast spell=(\d+) target=0x([0-9A-Fa-f]{8}): projectile '
# The angle the turn-rate probe asks the simulator to turn her through (fight-sim matchup --turn-degrees), and the words its answer carries ('ACE's turn <s> s').
$script:ProbeDegrees = 90
# The seconds with no attack read after which a creature is no longer on her: the fight's self-defence forgets an attacker after this long (FightOptions.DefaultDefendForgetSeconds).
$script:ForgetSeconds = 20

function Get-DoraMeasureHeaders { return @{ Grounds = $script:GroundsHeader; Kinds = $script:KindsHeader; Retreats = $script:RetreatsHeader; Packs = $script:PacksHeader } }

function ConvertFrom-DoraTime([string] $Text) {
    $at = [datetime]::MinValue
    if ([datetime]::TryParse($Text, $script:Invariant, [Globalization.DateTimeStyles]'AdjustToUniversal, AssumeUniversal', [ref] $at)) { return $at }
    return $null
}

function Format-DoraNumber($Value, [string] $Format = '0') { if ($null -eq $Value) { return '' } return ([double]$Value).ToString($Format, $script:Invariant) }

function Read-DoraGameLog {
    <# The game's log lines as @{ At (UTC); Level; Category; Text }, in time order, lines of one stamp in the file's order. A line with no stamp is kept with the stamp before it. #>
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
    # Stable: lines of one millisecond keep the file's order (the emergency's potion check before its drain's try line, both at 17:44:53.687 in the level-40 Pyreal Repository run).
    return @($out | Sort-Object { $_.At } -Stable)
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
      One run folder of tools/dora.ps1 (cache/dora/<tag>): dora.log, order-console.txt and game-logs/lifestone*.log. Returns what the rows are made from: the ground, her guid (Self, '' when the order
      names none), the hunt's window (from the game log's first 'lease-armed:' or 'lease on:' line to its last 'lease end:' line, else to the log's end), the order's end, the fights, kills, retreats,
      deaths, trips and the rating's lines.
    #>
    param([string] $Run)
    $tag = Split-Path -Leaf $Run
    $doraLog = @(Get-Content -LiteralPath (Join-Path $Run 'dora.log') -ErrorAction SilentlyContinue)
    $start = [string](@($doraLog | Where-Object { $_ -match '\[dora\] start tag=' }) | Select-Object -First 1)
    $ground = if ($start -match 'test=hunt (\S+) ') { $Matches[1] } else { '' }
    $orderText = @(Get-Content -LiteralPath (Join-Path $Run 'order-console.txt') -ErrorAction SilentlyContinue)
    $orders = @(Read-DoraOrderLines $orderText)
    # Her guid, from the order's drop line ("[order] o-1 '<order>' for Dora (0x<guid>) dropped at ...").
    $self = [string](@($orderText | ForEach-Object { if ($_ -match "' for .+? \(0x([0-9A-Fa-f]{8})\) dropped") { $Matches[1].ToUpperInvariant() } }) | Select-Object -First 1)
    $files = @(Get-ChildItem -LiteralPath (Join-Path $Run 'game-logs') -Filter 'lifestone*.log' -File -ErrorAction SilentlyContinue | Sort-Object Name)
    $game = @(Read-DoraGameLog @($files | ForEach-Object { Get-Content -LiteralPath $_.FullName }))
    # The slot's log rotates, so game-logs also holds the run before this one (lifestone.1.log): only the lines from this run's start on are its own.
    $begun = if ($start -match '^(\S+Z) \[dora\] start') { ConvertFrom-DoraTime $Matches[1] } else { $null }
    if ($null -ne $begun) { $game = @($game | Where-Object { $_.At -ge $begun }) }
    $info = @{ Tag = $tag; Ground = $ground; Orders = $orders; Self = $self; Game = $game; From = $null; To = $null; Landblock = ''; LeaseEnd = '' }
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
    # A generated ground is named auto-<name>-<landblock> (docs/session.md section 217.5); its hops write no 'stands in its landblock' line.
    elseif ($ground -match '^auto-.+-([0-9A-Fa-f]{4})$') { $info.Landblock = $Matches[1].ToUpperInvariant() }
    return $info
}

function Get-DoraHuntLines($Run) { return @($Run.Game | Where-Object { $null -ne $Run.From -and $_.At -ge $Run.From -and $_.At -le $Run.To }) }

function Get-DoraNamesSeen($Run) {
    $names = @{}
    foreach ($l in $Run.Game) { foreach ($m in [regex]::Matches($l.Text, "'([^']{2,60})' 0x[0-9A-Fa-f]{8}")) { $n = $m.Groups[1].Value; if ($n -notmatch '^(Corpse|Treasure) of ') { $names[$n] = $true } } }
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

function Get-DoraDecisions {
    <# The fight's decide lines among -Lines, by target guid: @{ <GUID> = List of @{ At; M (the target's distance, metres); Health; Stamina; Mana (her points, each @{ Now; Max } or $null) } }. #>
    param($Lines)
    $out = @{}
    foreach ($l in $Lines) {
        if ($l.Text -notmatch $script:DecidePattern) { continue }
        $g = $Matches[1].ToUpperInvariant()
        $d = @{ At = $l.At; M = [double]::Parse($Matches[2], $script:Invariant); Health = $null; Stamina = $null; Mana = $null }
        if ($l.Text -match '\| mage health (\d+)/(\d+), mana (\d+)/(\d+), stamina (\d+)/(\d+)') {
            $d.Health = @{ Now = [int]$Matches[1]; Max = [int]$Matches[2] }; $d.Mana = @{ Now = [int]$Matches[3]; Max = [int]$Matches[4] }; $d.Stamina = @{ Now = [int]$Matches[5]; Max = [int]$Matches[6] }
        }
        if (-not $out.ContainsKey($g)) { $out[$g] = [Collections.Generic.List[object]]::new() }
        $out[$g].Add($d)
    }
    return $out
}

function Find-DoraDecision {
    <# The decision (Get-DoraDecisions) that picked a cast at -Guid at -At: the latest naming it at or before -At, at most DecideSeconds before; $null when there is none. #>
    param([hashtable] $Decisions, [string] $Guid, [datetime] $At)
    if (-not $Guid -or -not $Decisions.ContainsKey($Guid)) { return $null }
    $found = $null
    foreach ($d in $Decisions[$Guid]) { if ($d.At -le $At -and ($At - $d.At).TotalSeconds -le $script:DecideSeconds) { $found = $d } }
    return $found
}

function Get-DoraEmergencyStart {
    <#
      Her vitals at a first cast at -At that the emergency made (@{ Health; Stamina; Mana; From = 'emergency' } of @{ Now; Max }), or $null: -Potion, the latest potion line (PotionPattern), at most
      DecideSeconds before, gives her health and mana; -Policy, the latest vitals policy line (PolicyPattern), at most WindowSeconds before, her stamina and the maxima of stamina and mana.
    #>
    param($Potion, $Policy, [datetime] $At)
    if ($null -eq $Potion -or $null -eq $Policy) { return $null }
    if (($At - $Potion.At).TotalSeconds -gt $script:DecideSeconds -or ($At - $Policy.At).TotalSeconds -gt $script:WindowSeconds) { return $null }
    return @{ Health = @{ Now = $Potion.Health; Max = $Potion.HealthMax }; Stamina = @{ Now = $Policy.Stamina; Max = $Policy.StaminaMax }; Mana = @{ Now = $Potion.Mana; Max = $Policy.ManaMax }; From = 'emergency' }
}

function Get-DoraCastEnds {
    <#
      What follows her try line at -Index, a cast at -Guid, until her next try line or CastEndSeconds: @{ HandsWait; SendWait; FlightM }. HandsWait is the session's 'Cast spell=<id> target=0x<guid>: waits
      <s> s for her hands to come back to Ready', 0 with no such line. SendWait is the rest of the time to the order 'm6-live-position: order: the server turns the mage to <name> 0x<guid>', $null with
      no such line. FlightM is the distance of its in-flight line ('in flight: <spell> at 0x<guid>, ... (<shape>, <m> m at <speed> m/s)'), the centre-to-centre distance at the release, $null with none.
      TurnAt and ReleaseAt are the turn order's and the release's (ReleasePattern) times, $null with none.
    #>
    param($Lines, [int] $Index, [string] $Guid)
    $at = $Lines[$Index].At
    $hands = 0.0; $handsRead = $false; $turn = $null; $flight = $null; $release = $null
    for ($j = $Index + 1; $j -lt $Lines.Count; $j++) {
        $l = $Lines[$j]
        if (($l.At - $at).TotalSeconds -gt $script:CastEndSeconds -or $l.Text -match '^fight [a-z ]+: try \d+ ') { break }
        if (-not $handsRead -and $l.Text -match "^Cast spell=\d+ target=0x$Guid`: waits ([\d.]+) s for her hands") { $hands = [double]::Parse($Matches[1], $script:Invariant); $handsRead = $true }
        elseif ($null -eq $turn -and $l.Text -match "^m6-live-position: order: the server turns the mage to .+? 0x$Guid`:") { $turn = $l.At }
        elseif ($null -eq $flight -and $l.Text -match "^in flight: .+? at 0x$Guid, .*\(\w+, ([\d.]+) m at ") { $flight = [double]::Parse($Matches[1], $script:Invariant) }
        elseif ($null -eq $release -and $l.Text -match $script:ReleasePattern -and $Matches[2] -eq $Guid) { $release = $l.At }
    }
    return @{ HandsWait = $hands; SendWait = $(if ($null -ne $turn) { ($turn - $at).TotalSeconds - $hands } else { $null }); FlightM = $flight; TurnAt = $turn; ReleaseAt = $release }
}

function Get-DoraReleasePairs {
    <#
      Her cast cycles at one target in -Lines: @{ Guid; At; Gap; Spell } for each two releases (ReleasePattern) at one guid with no try line between them but the second cast's one try at it, so no
      fizzle, no self cast and no cast at another creature lies between. Gap is the seconds between the releases; Spell the second's id.
    #>
    param($Lines)
    $out = [Collections.Generic.List[object]]::new()
    $last = $null; $tries = @()
    foreach ($l in $Lines) {
        if ($l.Text -match '^fight [a-z ]+: try \d+ ') { $tries += $(if ($l.Text -match $script:CastPattern) { $Matches[1].ToUpperInvariant() } else { '' }); continue }
        if ($l.Text -notmatch $script:ReleasePattern) { continue }
        $g = $Matches[2].ToUpperInvariant(); $spell = $Matches[1]
        if ($null -ne $last -and $last.Guid -eq $g -and $tries.Count -eq 1 -and $tries[0] -eq $g) { $out.Add(@{ Guid = $g; At = $l.At; Gap = ($l.At - $last.At).TotalSeconds; Spell = $spell }) }
        $last = @{ Guid = $g; At = $l.At }; $tries = @()
    }
    return @($out)
}

function Get-DoraOneCast {
    <# The simulator's seconds for one cast of spell -Id ('fight-sim cast <id>', its 'one cast: <s> s' line), asked once a spell (-Cache); $null when it printed none. #>
    param([scriptblock] $Sim, [string[]] $Her, [string] $Id, [hashtable] $Cache)
    if (-not $Cache.ContainsKey($Id)) {
        $text = [string](& $Sim (@('cast', $Id) + @($Her)))
        $Cache[$Id] = if ($text -match 'one cast: ([\d.]+) s') { [double]::Parse($Matches[1], $script:Invariant) } else { $null }
    }
    return $Cache[$Id]
}

function Get-DoraCastOverhead {
    <#
      The client's overhead a cast over -Pairs (Get-DoraReleasePairs): the mean of each pair's gap less the simulator's one cast of its second spell (Get-DoraOneCast). @{ Seconds (or $null);
      Words }.
    #>
    param($Pairs, [scriptblock] $Sim, [string[]] $Her, [hashtable] $Cache)
    $over = @(); $spells = [ordered]@{}
    foreach ($p in @($Pairs)) {
        $one = Get-DoraOneCast -Sim $Sim -Her $Her -Id $p.Spell -Cache $Cache
        if ($null -eq $one) { continue }
        $over += $p.Gap - $one
        $spells[$p.Spell] = $one
    }
    $mean = Get-DoraMean $over
    $words = "live_cast_overhead_s: over $($over.Count) of $(@($Pairs).Count) pairs of releases at one target ('CastSpell (Automation) Confirmed: Cast spell=<id> target=0x<guid>: projectile' lines with only the second cast's one try between), the mean release to release, $(Format-DoraNumber (Get-DoraMean @($Pairs | ForEach-Object { $_.Gap })) '0.000') s, less the second spell's 'one cast: <s> s' of fight-sim cast <id> ($((@($spells.Keys | ForEach-Object { "$_ $(Format-DoraNumber $spells[$_] '0.00') s" })) -join ', '))"
    return @{ Seconds = $mean; Words = $words }
}

function Get-DoraSwitch {
    <#
      The time a target switch costs her in -Lines' pack fights: over her casts in the -Windows (@{ From; To }), each with a turn order and a release (Get-DoraCastEnds), the mean turn order to
      release at a creature other than her last cast's less the mean at the same one. @{ Seconds (or $null); New; Same }.
    #>
    param($Lines, $Windows)
    $new = @(); $same = @(); $prev = ''
    for ($i = 0; $i -lt $Lines.Count; $i++) {
        if ($Lines[$i].Text -notmatch $script:CastPattern) { continue }
        $g = $Matches[1].ToUpperInvariant(); $at = $Lines[$i].At
        $inside = @($Windows | Where-Object { $at -ge $_.From -and $at -le $_.To }).Count -gt 0
        if ($inside -and $prev) {
            $e = Get-DoraCastEnds -Lines $Lines -Index $i -Guid $g
            if ($null -ne $e.TurnAt -and $null -ne $e.ReleaseAt -and $e.ReleaseAt -gt $e.TurnAt) {
                $s = ($e.ReleaseAt - $e.TurnAt).TotalSeconds
                if ($g -eq $prev) { $same += $s } else { $new += $s }
            }
        }
        $prev = $g
    }
    $a = Get-DoraMean $new; $b = Get-DoraMean $same
    return @{ Seconds = $(if ($null -ne $a -and $null -ne $b) { $a - $b } else { $null }); New = $new.Count; Same = $same.Count; NewMean = $a; SameMean = $b }
}

function Get-DoraTurnRate {
    <# Her turn's seconds for ProbeDegrees, from the simulator ('matchup <wcid> --turn-degrees 90': its 's a kill' line's 'ACE's turn <s> s'); $null when it gives none. #>
    param([scriptblock] $Sim, [string[]] $Her, [string] $Wcid)
    $text = [string](& $Sim (@('matchup', $Wcid) + @($Her) + @('--turn-degrees', "$($script:ProbeDegrees)")))
    if ($text -match "ACE's turn ([\d.]+) s") { return [double]::Parse($Matches[1], $script:Invariant) }
    return $null
}

function Get-DoraMean {
    param($Values)
    $v = @($Values | Where-Object { $null -ne $_ } | ForEach-Object { [double]$_ })
    if ($v.Count -eq 0) { return $null }
    return ($v | Measure-Object -Average).Average
}

function Get-DoraFirstCastOptions {
    <#
      The simulator's options for the first casts of -Kills (each with OpenM, OpenFlight, HandsWait, SendWait): @{ Options (ordered: --distance, --hands-wait, --send-wait, each the mean over the
      casts that have it); Columns (@{ live_open_m; live_hands_wait_s; live_send_wait_s }); Words }. A mean, not a median: the simulator's kill is a mean, and its flight is linear in the distance.
    #>
    param($Kills, [string] $What)
    $k = @($Kills | Where-Object { $null -ne $_.HandsWait })
    $open = Get-DoraMean @($Kills | ForEach-Object { $_.OpenM })
    $hands = Get-DoraMean @($k | ForEach-Object { $_.HandsWait })
    $send = Get-DoraMean @($k | ForEach-Object { $_.SendWait })
    $options = [ordered]@{}
    $columns = @{ live_open_m = ''; live_hands_wait_s = ''; live_send_wait_s = '' }
    if ($null -ne $open) { $columns.live_open_m = Format-DoraNumber $open '0.0'; $options['--distance'] = $columns.live_open_m }
    if ($null -ne $hands) { $columns.live_hands_wait_s = Format-DoraNumber $hands '0.000'; $options['--hands-wait'] = $columns.live_hands_wait_s }
    if ($null -ne $send) { $columns.live_send_wait_s = Format-DoraNumber ([Math]::Max(0.0, $send)) '0.000'; $options['--send-wait'] = $columns.live_send_wait_s }
    $flights = @($Kills | Where-Object { $null -ne $_.OpenM -and $_.OpenFlight }).Count
    $decided = @($Kills | Where-Object { $null -ne $_.OpenM -and -not $_.OpenFlight }).Count
    $sends = @($k | Where-Object { $null -ne $_.SendWait }).Count
    $waited = @($k | Where-Object { $_.HandsWait -gt 0 }).Count
    $words = "over $What, her first cast at each: live_open_m, the mean distance ($flights from its 'in flight: <spell> at 0x<guid>, ... (<shape>, <m> m at' line, $decided with no projectile from the '[fight] decide: ... (health ..., <m> m' line that picked it, at most $($script:DecideSeconds) s before)"
    $words += "; live_hands_wait_s, the mean of 'Cast spell=<id> target=0x<guid>: waits <s> s for her hands to come back to Ready' over $($k.Count) first casts ($waited with such a line, the rest 0)"
    $words += "; live_send_wait_s, the mean over the $sends that have the order 'm6-live-position: order: the server turns the mage to <name> 0x<guid>' of the seconds from the try line to it less the hands wait$(if ($null -ne $send -and $send -lt 0) { ' (negative, passed as 0)' })"
    return @{ Options = $options; Columns = $columns; Words = $words }
}

function Invoke-DoraSim {
    <#
      -Sim on -Base and as many of -Options (option to value, in order) as it knows: an option it refuses ('unknown option <name>', Program.cs) is dropped and the simulator asked again.
      @{ Text; Args (the arguments it answered); Refused (the options dropped) }.
    #>
    param([scriptblock] $Sim, [string[]] $Base, $Options)
    $opts = [ordered]@{}
    if ($Options) { foreach ($key in @($Options.Keys)) { $opts[$key] = $Options[$key] } }
    $refused = @()
    while ($true) {
        $simArgs = @($Base) + @(foreach ($key in $opts.Keys) { $key; [string]$opts[$key] })
        $text = [string](& $Sim $simArgs)
        if ($text -match $script:UnknownOption -and $opts.Contains($Matches[1])) { $refused += $Matches[1]; $opts.Remove($Matches[1]); continue }
        return @{ Text = $text; Args = $simArgs; Refused = $refused }
    }
}

function Get-DoraRefusedWords {
    param($Refused)
    if (@($Refused).Count -eq 0) { return '' }
    return "; this fight-sim refused $(@($Refused) -join ', ') ('unknown option <name>'), so $(if (@($Refused).Count -eq 1) { 'it was' } else { 'they were' }) not passed"
}

function Get-DoraMedian {
    param($Values)
    $v = @($Values | Where-Object { $null -ne $_ } | ForEach-Object { [double]$_ } | Sort-Object)
    if ($v.Count -eq 0) { return $null }
    $mid = [int][Math]::Floor($v.Count / 2)
    if ($v.Count % 2 -eq 1) { return $v[$mid] }
    return ($v[$mid - 1] + $v[$mid]) / 2
}

function Get-DoraKills {
    <#
      The hunt's kills: @{ N; At; Kind; Casts (or $null); Guid; Began (or $null); CastsAt; OpenM (or $null) } from the lines 'kill N: casts=C (<death message>)' and 'kill N: <death message>'. The game
      writes both lines for one death, the casts line first (the live logs of 2026-12-03): a line of the same N within 2 s of the last kill is that kill. Casts is that line's C, every cast since the
      kill before (FightScenario.Outdoor.cs). Guid is the one the kill's loot line names ("the kill of '<kind>' 0x<guid>", within 2 s after it), empty when there is none; Began is her first fight cast at
      that guid ('fight bolt|opener|harm|drain|stamina drain: try N <spell> (<id>) at 0x<guid>'); CastsAt counts those try lines at it up to the kill. OpenM, HandsWait and SendWait are her first
      cast's (Get-DoraCastEnds): the distance its in-flight line gives, else, for a cast with no projectile (an opener, Harm Other, a drain), the decision's that picked it (Find-DoraDecision; OpenFlight
      says which); Bolts holds the spell of each first try of a bolt at it. BoltsAt counts the 'fight bolt' try lines among CastsAt (the bolts and their shapes), and CastsBy each label's (bolt, opener,
      harm, drain, stamina drain). Start is her vitals at her first cast (@{ Health; Stamina; Mana; From } of @{ Now; Max }, or $null): the decision's (From 'decide'); else, when the emergency's
      first cast has no decision, its potion line's health and mana and the latest vitals policy line's stamina (From 'emergency', Get-DoraEmergencyStart).
    #>
    param($Run)
    $names = Get-DoraNamesSeen $Run
    $hunt = @(Get-DoraHuntLines $Run)
    $decisions = Get-DoraDecisions $hunt
    $out = [Collections.Generic.List[object]]::new()
    $firstCast = @{}
    $firstEnds = @{}
    $firstEmergency = @{}
    $castsAt = @{}
    $castsBy = @{}
    $bolts = @{}
    $potion = $null; $policy = $null
    for ($i = 0; $i -lt $hunt.Count; $i++) {
        $l = $hunt[$i]
        if ($l.Text -match $script:PotionPattern) { $potion = @{ At = $l.At; Health = [int]$Matches[1]; HealthMax = [int]$Matches[2]; Mana = [int]$Matches[3] }; continue }
        if ($l.Text -match $script:PolicyPattern) { $policy = @{ At = $l.At; Stamina = [int]$Matches[3]; StaminaMax = [int]$Matches[4]; ManaMax = [int]$Matches[6] }; continue }
        if ($l.Text -match '^fight (bolt|opener|harm|drain|stamina drain): try (\d+) (.+?) \(\d+\) at 0x([0-9A-Fa-f]{8})') {
            $g = $Matches[4].ToUpperInvariant()
            if (-not $firstCast.ContainsKey($g)) {
                $firstCast[$g] = $l.At; $firstEnds[$g] = Get-DoraCastEnds -Lines $hunt -Index $i -Guid $g
                $firstEmergency[$g] = Get-DoraEmergencyStart -Potion $potion -Policy $policy -At $l.At
            }
            $castsAt[$g] = 1 + $(if ($castsAt.ContainsKey($g)) { $castsAt[$g] } else { 0 })
            if (-not $castsBy.ContainsKey($g)) { $castsBy[$g] = @{ bolt = 0; opener = 0; harm = 0; drain = 0; 'stamina drain' = 0 } }
            $castsBy[$g][$Matches[1]]++
            if ($Matches[1] -eq 'bolt' -and $Matches[2] -eq '1') { if (-not $bolts.ContainsKey($g)) { $bolts[$g] = [Collections.Generic.List[string]]::new() }; $bolts[$g].Add($Matches[3]) }
            continue
        }
        if ($l.Text -match '^kill (\d+): casts=(\d+) \((.*)\)$') { $n = [int]$Matches[1]; $casts = [int]$Matches[2]; $message = $Matches[3] }
        elseif ($l.Text -match '^kill (\d+): (.+)$') { $n = [int]$Matches[1]; $casts = $null; $message = $Matches[2] }
        else { continue }
        $prev = if ($out.Count -gt 0) { $out[$out.Count - 1] } else { $null }
        if ($null -ne $prev -and $prev.N -eq $n -and ($l.At - $prev.At).TotalSeconds -le 2) {
            if ($null -eq $prev.Casts) { $prev.Casts = $casts }
            continue
        }
        $kind = Get-DoraKindOf $message $names
        $guid = ''
        for ($j = $i + 1; $j -lt $hunt.Count -and ($hunt[$j].At - $l.At).TotalSeconds -le 2; $j++) {
            if ($hunt[$j].Text -match "the kill of '([^']+)' 0x([0-9A-Fa-f]{8})" -and $Matches[1] -eq $kind) { $guid = $Matches[2].ToUpperInvariant(); break }
        }
        $began = if ($guid -and $firstCast.ContainsKey($guid)) { $firstCast[$guid] } else { $null }
        $open = if ($null -ne $began) { Find-DoraDecision $decisions $guid $began } else { $null }
        $ends = if ($null -ne $began) { $firstEnds[$guid] } else { $null }
        $openM = if ($ends -and $null -ne $ends.FlightM) { $ends.FlightM } elseif ($open) { $open.M } else { $null }
        $by = if ($guid -and $castsBy.ContainsKey($guid)) { $castsBy[$guid] } else { @{ bolt = 0; opener = 0; harm = 0; drain = 0; 'stamina drain' = 0 } }
        $start = if ($open -and $null -ne $open.Health) { @{ Health = $open.Health; Stamina = $open.Stamina; Mana = $open.Mana; From = 'decide' } }
        elseif ($null -ne $began -and -not $open) { $firstEmergency[$guid] }
        else { $null }
        $out.Add(@{ N = $n; At = $l.At; Kind = $kind; Casts = $casts; Guid = $guid; Began = $began; CastsAt = $(if ($guid -and $castsAt.ContainsKey($guid)) { $castsAt[$guid] } else { 0 })
                BoltsAt = $by.bolt; CastsBy = $by; Start = $start
                OpenM = $openM; OpenFlight = [bool]($ends -and $null -ne $ends.FlightM); HandsWait = $(if ($ends) { $ends.HandsWait } else { $null }); SendWait = $(if ($ends) { $ends.SendWait } else { $null })
                Bolts = @(if ($guid -and $bolts.ContainsKey($guid)) { $bolts[$guid] }) })
    }
    return @($out)
}

function Read-FightSimMatchup {
    <#
      The columns from 'fight-sim matchup <creature> --her Dora': @{ Wcid; Spell; CastsAKill; SAKill; SAKillAllIn; DmgS1; XpH1; Death1 }, or @{ Ambiguous = @(ids) } when the name fits several
      weenies. Her spell is the one its 'her bolt here: <spell>, ...' line names: the client's war pick under its cap, or with --element the highest level of that line under it. A table row's name
      drops the ' ^' that marks a spell above the cap and the ' ~' that marks one the fight does not cast at that creature. With no such line, or no row of its spell, Spell and its columns stay empty and NoPick says why. SAKillAllIn is that line's 's a kill all in' (with
      the time to win back the mana); DmgS1 is 'as the live measure reads it: <n> health a second' (given --contact-spans), else 'all together: <n> health a second from one of them'; the xp and the death are the 'ALL IN WITH HER HEALS' table's '1 on her' row.
    #>
    param([string] $Text)
    $lines = @($Text -split "`r?`n")
    if ($Text -match 'fits \d+ creature weenies') { return @{ Ambiguous = @($lines | Where-Object { $_ -match '^\s+(\d+)\s+level\s' } | ForEach-Object { $null = $_ -match '^\s+(\d+)'; $Matches[1] }) } }
    $sim = @{ Wcid = ''; Spell = ''; CastsAKill = ''; SAKill = ''; SAKillAllIn = ''; DmgS1 = ''; XpH1 = ''; Death1 = ''; NoPick = ''; Ambiguous = @() }
    if ($Text -match 'AGAINST .+ \(weenie (\d+),') { $sim.Wcid = $Matches[1] }
    $pick = if ($Text -match "her bolt here: ([^,\r\n]+), ") { $Matches[1] } else { '' }
    if ($Text -match "her bolt here: [^\r\n]*?([\d.]+) s a kill all in") { $sim.SAKillAllIn = $Matches[1] }
    if ($Text -match 'as the live measure reads it: ([\d.]+) health a second') { $sim.DmgS1 = $Matches[1] }
    elseif ($Text -match 'all together: ([\d.]+) health a second from one of them') { $sim.DmgS1 = $Matches[1] }
    $shape = '^\s+(?<name>.+?)(?: [\^~])?\s+\d+ %\s+[\d.]+ %\s+\S+\s+\S+\s+\S+\s+[\d.]+ %\s+\S+\s+\S+\s+(?<casts>[\d.]+) \(90% <=\s*\d+\)\s+(?<s>[\d.]+)\s'
    $rows = @($lines | Where-Object { $_ -match $shape } | ForEach-Object { $null = $_ -match $shape; @{ Name = $Matches.name; Casts = $Matches.casts; S = $Matches.s } })
    $sim.Rows = $rows
    $row = @($rows | Where-Object { $_.Name -eq $pick }) | Select-Object -First 1
    if ($row) { $sim.Spell = $row.Name; $sim.CastsAKill = $row.Casts; $sim.SAKill = $row.S }
    elseif ($pick) { $sim.NoPick = "its pick $pick has no row in its table" }
    else { $sim.NoPick = "it printed no 'her bolt here' line" }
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
    <#
      'she dies' and 's to clear' of the 'WITH HER HEALS' row '<n> at once' of 'fight-sim matchup --pack': @{ Death; FightS; Why }, empty strings when the row is not there. A row whose 's to clear' is
      '-' (no fight won) leaves FightS empty; Why says what is missing.
    #>
    param([string] $Text, [int] $Count)
    foreach ($line in ($Text -split "`r?`n")) {
        if ($line -match "^\s+$Count at once\s+([\d.]+) %\s+[\d.]+ %\s+[\d.]+ %\s+\S+\s+\S+\s+\S+\s+\S+\s+(\S+)") {
            $death = $Matches[1]; $read = $Matches[2]
            $clear = if ($read -match '^[\d.]+$') { $read } else { '' }
            return @{ Death = $death; FightS = $clear; Why = $(if ($clear) { '' } else { "its '$Count at once' row has no s to clear (no fight won)" }) }
        }
    }
    return @{ Death = ''; FightS = ''; Why = "it printed no '$Count at once' row" }
}

function Read-FightSimElements {
    <# The bolt lines of 'fight-sim elements' (the client's SpellPlan.BoltLineNames and WarSpellData.BoltLineIds): @(@{ Element; Line; Ids }), empty when it printed none. #>
    param([string] $Text)
    return @(($Text -split "`r?`n") | ForEach-Object {
            if ($_ -match '^\s*(?<element>[a-z]+): (?<line>.+?) \((?<ids>\d+(?:, \d+)*)\)\s*$') {
                @{ Element = $Matches.element; Line = $Matches.line; Ids = @($Matches.ids -split ', ' | ForEach-Object { [uint32]$_ }) }
            }
        })
}

function Get-DoraLineChanges {
    <#
      Every line the fight took in hand in the run, in time order: @{ At; Element; Line }. Each is a '[fight] element:' line of the run: the start line ('the fight starts on <line>, ...', or '...: the fight
      starts on <line>; ...' when the plan's line is not castable), the line's name mapped through -Elements; or a change line ('element: <name> (<wcid>): <from> -> <spell> (<id>), the line that
      hits it hardest ...'), the spell's id mapped through -Elements' ids. A line it names that -Elements does not hold is left out. Each fight station's start (FightStartPattern) is a change to fire with
      Reset set: a fight with no ground plan, or whose plan is fire, writes no start line and starts on fire; a start line after it in the same fight then supersedes it.
    #>
    param($Run, $Elements)
    $out = [Collections.Generic.List[object]]::new()
    $fire = @($Elements | Where-Object { $_.Element -eq 'fire' }) | Select-Object -First 1
    foreach ($l in $Run.Game) {
        if ($l.Category -eq 'autopilot' -and $l.Text -match $script:FightStartPattern) { $out.Add(@{ At = $l.At; Element = 'fire'; Line = $(if ($fire) { $fire.Line } else { 'fire' }); Reset = $true }); continue }
        if ($l.Category -ne 'fight' -or $l.Text -notmatch '^element: ') { continue }
        $e = $null
        if ($l.Text -match 'the fight starts on (?<line>[^,;]+)[,;]') { $name = $Matches.line; $e = @($Elements | Where-Object { $_.Line -eq $name }) | Select-Object -First 1 }
        elseif ($l.Text -match '^element: .+ \(\d+\): .+? -> .+? \((?<id>\d+)\), the line that hits it hardest') { $id = [uint32]$Matches.id; $e = @($Elements | Where-Object { $_.Ids -contains $id }) | Select-Object -First 1 }
        if ($e) { $out.Add(@{ At = $l.At; Element = $e.Element; Line = $e.Line; Reset = $false }) }
    }
    return @($out)
}

function Get-DoraInHand {
    <#
      The line in hand most often at -Times (each the latest of -Changes at or before it; Get-DoraLineChanges): @{ Element; Line; Read; Of } with Read the times that had a line, or $null when none had.
      An equal count goes to the element first in name order.
    #>
    param($Changes, $Times)
    $times = @($Times)
    $changes = @($Changes | Where-Object { $null -ne $_ }) # an empty list a caller's 'if' passed on comes as $null
    $held = @(foreach ($t in $times) { $c = @($changes | Where-Object { $_.At -le $t }) | Select-Object -Last 1; if ($c) { $c } })
    if ($held.Count -eq 0) { return $null }
    $top = @($held | Group-Object { $_.Element } | Sort-Object { -$_.Count }, Name)[0]
    return @{ Element = $top.Name; Line = $top.Group[0].Line; Read = $top.Count; Of = $times.Count; Any = $held.Count; Resets = @($top.Group | Where-Object { $_.Reset }).Count }
}

function Get-DoraInHandWords {
    <# The source's words for what was passed as --in-hand (-What names the times it was read at). #>
    param($InHand, [string] $What)
    if ($null -eq $InHand) { return "no --in-hand: no '[fight] element:' line or fight station start of the run lies before $What, so a tie goes to fire (the line a fight with no ground plan starts on)" }
    $resets = if ($InHand.Resets -gt 0) { "; at $($InHand.Resets) of them a fight station's start with no start line after it, so fire (FightScenario.Element.cs)" } else { '' }
    return "--in-hand $($InHand.Element): $($InHand.Line), the line in hand at $($InHand.Read) of $($InHand.Of) of $What (the latest '[fight] element:' line or fight station start before each; $($InHand.Any) had one$resets)"
}

function Resolve-DoraKind {
    <#
      A kind's simulator read: @{ Wcid; Sim; Why; Shared }. A name that fits several weenies takes the one placed in the run's landblock (-PlacedOf returns '<wcid> <count>' rows of the read-only SELECT on
      ace_world.landblock_instance), the most placed when several are; Shared then names every weenie of the name placed there ('214 x9, 6640 x9'), when more than one is. -Sim runs fight-sim with the arguments given and returns its text. -InHand is the element of the line in hand, passed as --in-hand;
      -Options (option to value, in order: Get-DoraFirstCastOptions') are passed as far as the simulator knows them (Invoke-DoraSim), and Why names any it refused.
    #>
    param([string] $Kind, [scriptblock] $Sim, [scriptblock] $PlacedOf, [string] $Landblock, [string[]] $Her = @('--her', 'Dora'), [string] $InHand = '', $Options = $null)
    if ($InHand) { $Her = @($Her) + @('--in-hand', $InHand) }
    $call = Invoke-DoraSim -Sim $Sim -Base (@('matchup', $Kind) + $Her) -Options $Options
    $text = $call.Text
    $Her = @($call.Args | Select-Object -Skip 2)
    $refused = Get-DoraRefusedWords $call.Refused
    $read = Read-FightSimMatchup $text
    $how = "fight-sim matchup '$Kind' $($Her -join ' ')$refused"
    $shared = ''
    if (@($read.Ambiguous).Count -gt 0) {
        $ids = @($read.Ambiguous)
        if (-not $Landblock) { return @{ Wcid = ''; Sim = $null; Why = "not simulated: $Kind fits $($ids -join ', '), and the log names no landblock she started in" } }
        $placed = @(& $PlacedOf $Landblock $ids | ForEach-Object { $p = @("$_".Trim() -split '\s+'); if ($p.Count -ge 2 -and $p[0] -match '^\d+$') { @{ Wcid = $p[0]; Count = [int]$p[1] } } } | Sort-Object { -$_.Count })
        if ($placed.Count -eq 0) { return @{ Wcid = ''; Sim = $null; Why = "not simulated: $Kind fits $($ids -join ', '), none placed in 0x$Landblock" } }
        $wcid = $placed[0].Wcid
        $read = Read-FightSimMatchup ([string](& $Sim (@('matchup', $wcid) + $Her)))
        $how = "fight-sim matchup $wcid $($Her -join ' ') ($Kind fits $($ids -join ', '); landblock_instance in 0x$Landblock places $(($placed | ForEach-Object { "$($_.Wcid) x$($_.Count)" }) -join ', '))"
        if ($placed.Count -gt 1) { $shared = ($placed | ForEach-Object { "$($_.Wcid) x$($_.Count)" }) -join ', ' }
    }
    if (-not $read.Wcid) { return @{ Wcid = ''; Sim = $null; Why = "not simulated: $how printed no matchup: $((@($text -split "`r?`n" | Where-Object { $_.Trim() }) | Select-Object -First 1))" } }
    return @{ Wcid = $read.Wcid; Sim = $read; Why = $how; Shared = $shared }
}

function Get-DoraHitsOnHer {
    <#
      Every hit on her in the hunt: @{ At; Name; Damage }. A melee or missile blow is the fight's 'hit: <name> hit the player for N' line (ACE's damage notice, Player_Combat.cs DamageTarget); a creature's
      spell reaches her only as the Magic chat line '<name> <verb> you for N points with <spell>.' (SpellProjectile.cs DamageTarget), which has no hit line.
    #>
    param($Lines)
    return @($Lines | ForEach-Object {
            if ($_.Text -match '^hit: (.+?) hit the player for (\d+)') { @{ At = $_.At; Name = $Matches[1]; Damage = [int]$Matches[2] } }
            elseif ($_.Text -match 'text="(?:Critical hit! )?(.+?) \w+ you for (\d+) points? with ') { @{ At = $_.At; Name = $Matches[1]; Damage = [int]$Matches[2] } }
        })
}

function Get-DoraCreatureGuids {
    <#
      The guids of creatures in -Lines and where each is named: @{ Guids (a set); Named (@{ At; Guids } a line that names one) }. A guid is a creature's when she casts a fight spell at it, a target or
      decide line names it ('target 0x<guid> (<name>)', 'decide: <spell> on <name> 0x<guid>'), or one of -Names (the kinds she killed or that hit her) stands beside it, quoted or not: '<name>' 0x<guid>,
      <name> 0x<guid>, 0x<guid> (<name>), name="<name>" guid=0x<guid>. Once known, any mention of the guid names it, in whatever words, except in the [objects] and [session] lines: the first name
      every creature that comes into view or leaves it (created at up to 50 m: 'object created name=Quarrel ... dist_m=49.8' in the level-40 Chasm run), the second the client's appraisals of
      creatures nearby ('Identify (Automation) Confirmed: Identify guid=') and the server's acknowledgements of what a fight line already says.
    #>
    param($Lines, [string[]] $Names)
    $set = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $alt = (@($Names | Where-Object { $_ } | Sort-Object { -$_.Length } | ForEach-Object { [regex]::Escape($_) }) -join '|')
    $patterns = @($script:CastPattern, '^target 0x([0-9A-Fa-f]{8}) \(', $script:DecidePattern)
    if ($alt) { $patterns += @("(?:'(?:$alt)'|\b(?:$alt)) 0x([0-9A-Fa-f]{8})", "0x([0-9A-Fa-f]{8}) \((?:$alt)\)", "name=`"(?:$alt)`" guid=0x([0-9A-Fa-f]{8})") }
    foreach ($l in $Lines) {
        if ($l.Text.IndexOf('0x', [StringComparison]::Ordinal) -lt 0) { continue }
        foreach ($p in $patterns) { foreach ($m in [regex]::Matches($l.Text, $p)) { $null = $set.Add($m.Groups[1].Value.ToUpperInvariant()) } }
    }
    $named = [Collections.Generic.List[object]]::new()
    foreach ($l in $Lines) {
        if ($l.Category -in 'objects', 'session' -or $l.Text.IndexOf('0x', [StringComparison]::Ordinal) -lt 0) { continue }
        $here = @(foreach ($m in [regex]::Matches($l.Text, '0x([0-9A-Fa-f]{8})\b')) { $g = $m.Groups[1].Value.ToUpperInvariant(); if ($set.Contains($g)) { $g } })
        if ($here.Count -gt 0) { $named.Add(@{ At = $l.At; Guids = @($here | Sort-Object -Unique) }) }
    }
    return @{ Guids = $set; Named = @($named) }
}

function Get-DoraCrowdKills {
    <#
      The hunt's kills (Get-DoraKills) with OnHer, Solo and Others set. A kill is one at a time (Solo) only when it is timed (Began) and, from her first cast at it to its death, no other living creature's
      guid is named (Get-DoraCreatureGuids; Others counts them; a creature whose kill line came before her first cast at this one is not living), no other kind hits her, and at most one attacker is
      read on her ('<n> attacker(s)' in the 30 s before). Every other kill is in packs.
    #>
    param($Run)
    $kills = @(Get-DoraKills $Run)
    $hunt = @(Get-DoraHuntLines $Run)
    $hits = @(Get-DoraHitsOnHer $hunt)
    $creatures = @{}
    foreach ($k in $kills) { $creatures[$k.Kind] = $true }
    foreach ($h in $hits) { $creatures[$h.Name] = $true }
    $named = (Get-DoraCreatureGuids -Lines $hunt -Names @($creatures.Keys)).Named
    $died = @{}
    foreach ($k in $kills) { if ($k.Guid) { $died[$k.Guid] = $k.At } }
    foreach ($k in $kills) {
        $k.OnHer = Get-DoraAttackersBefore $hunt $k.At
        $k.Solo = $false
        $k.Others = 0
        if ($null -eq $k.Began -or $k.At -le $k.Began) { continue }
        $began = $k.Began; $at = $k.At; $self = $k.Guid
        $k.Others = @($named | Where-Object { $_.At -ge $began -and $_.At -le $at } | ForEach-Object { $_.Guids } | Where-Object { $_ -ne $self -and -not ($died.ContainsKey($_) -and $died[$_] -lt $began) } | Sort-Object -Unique).Count
        if ($k.OnHer -ge 2) { continue }
        $strangers = @($hits | Where-Object { $_.At -ge $began -and $_.At -le $at -and $_.Name -ne $k.Kind })
        $k.Solo = $k.Others -eq 0 -and $strangers.Count -eq 0
    }
    return $kills
}

function Get-DoraContactSpans {
    <#
      A kind's kills in contact (live_dmg_s): in each of -Kills with one or more of -Hits naming -Kind from her first cast to the kill, the span from its first hit to the kill and the damage after
      that hit. The span starts on a hit, so that hit's damage is left out; it ends at the kill, not at the last hit, so a creature that seldom swings is not cut off after a quick pair of hits.
      @{ Spans (seconds, in kill order); Windows (@{ From (that first hit); To; Guid } of each); Dealt; Seconds }.
    #>
    param($Kills, $Hits, [string] $Kind)
    $spans = [Collections.Generic.List[double]]::new(); $windows = [Collections.Generic.List[object]]::new(); $dealt = 0.0
    foreach ($k in @($Kills)) {
        $on = @($Hits | Where-Object { $_.Name -eq $Kind -and $_.At -ge $k.Began -and $_.At -le $k.At } | Sort-Object { $_.At })
        if ($on.Count -lt 1) { continue }
        $dealt += (@($on | Select-Object -Skip 1 | ForEach-Object { $_.Damage }) | Measure-Object -Sum).Sum
        $spans.Add(($k.At - $on[0].At).TotalSeconds)
        $windows.Add(@{ From = $on[0]; To = $k.At; Guid = $k.Guid })
    }
    return @{ Spans = @($spans); Windows = @($windows); Dealt = $dealt; Seconds = (@($spans) | Measure-Object -Sum).Sum }
}

function Get-DoraAttacksAtHer {
    <#
      Each creature named -Kind that the log reads attacking her, by guid: @{ <guid> = @(@{ From; To; Closed }) }, its episodes in time order. A creature attacks her on the fight's self-defence lines
      'self-defence: <name> 0x<guid> swings at the mage' (the server's swing order stuck to her), '... 0x<guid> attacked (<how>)' and 'a blow of <name> (damage notice) with no swing order: 0x<guid>,
      ... the notice is its', each written once a fight (FightScenario.SelfDefence.cs), and, given her guid -Self, the wire trace's 'm6-live-position: wire: <name> 0x<guid>: a movement order:
      type=Interpreted sticky=0x<her guid>', one for each swing it makes stuck to her (FightScenario.LivePosition.cs). An episode ends at the client's 'self-defence: <name> 0x<guid> is dead or
      gone' or '... has not attacked for <s> s' (Closed), or when no attack of it is read for over ForgetSeconds, the time the fight's self-defence forgets an attacker in.
    #>
    param($Lines, [string] $Kind, [string] $Self = '')
    $name = [regex]::Escape($Kind)
    $attack = "^self-defence: $name 0x([0-9A-Fa-f]{8}) (?:swings at the mage|attacked \()|^self-defence: a blow of $name \(damage notice\) with no swing order: 0x([0-9A-Fa-f]{8}),.* the notice is its"
    if ($Self) { $attack += "|^m6-live-position: wire: $name 0x([0-9A-Fa-f]{8}): a movement order: type=Interpreted sticky=0x$Self\b" }
    $close = "^self-defence: $name 0x([0-9A-Fa-f]{8}) (?:is dead or gone|has not attacked for )"
    $out = @{}
    foreach ($l in @($Lines)) {
        if ($l.Category -ne 'fight' -or $l.Text.IndexOf($Kind, [StringComparison]::Ordinal) -lt 0) { continue }
        if ($l.Text -match $attack) {
            $g = @($Matches[1], $Matches[2], $Matches[3] | Where-Object { $_ })[0].ToUpperInvariant()
            if (-not $out.ContainsKey($g)) { $out[$g] = [Collections.Generic.List[object]]::new() }
            $e = $out[$g]
            $last = if ($e.Count -gt 0) { $e[$e.Count - 1] } else { $null }
            if ($null -eq $last -or $last.Closed -or ($l.At - $last.To).TotalSeconds -gt $script:ForgetSeconds) { $e.Add(@{ From = $l.At; To = $l.At; Closed = $false }) }
            else { $last.To = $l.At }
        }
        elseif ($l.Text -match $close) {
            $g = $Matches[1].ToUpperInvariant()
            if ($out.ContainsKey($g) -and $out[$g].Count -gt 0 -and -not $out[$g][$out[$g].Count - 1].Closed) { $last = $out[$g][$out[$g].Count - 1]; $last.To = $l.At; $last.Closed = $true }
        }
    }
    return $out
}

function Get-DoraUncovered {
    <#
      The parts of one episode on her, -From to -To, outside the creature's own -Spans (@{ From (a hit); To }): @(@{ From; To; OpenFrom; OpenTo }). A part that ends where a span starts leaves that
      instant out (OpenTo), and one that starts where a span ends leaves it out (OpenFrom), so a span's own hits are never the part's.
    #>
    param([datetime] $From, [datetime] $To, $Spans)
    $parts = @(@{ From = $From; To = $To; OpenFrom = $false; OpenTo = $false })
    foreach ($s in @($Spans | Sort-Object { $_.From.At })) {
        $a = $s.From.At; $b = $s.To
        $parts = @(foreach ($p in $parts) {
                if ($b -lt $p.From -or $a -gt $p.To) { $p; continue }
                if ($a -gt $p.From) { @{ From = $p.From; To = $a; OpenFrom = $p.OpenFrom; OpenTo = $true } }
                if ($b -lt $p.To) { @{ From = $b; To = $p.To; OpenFrom = $true; OpenTo = $p.OpenTo } }
            })
    }
    return $parts
}

function Get-DoraAllContact {
    <#
      A kind's damage on her over all its kills, alone and in packs (live_dmg_s; docs/session.md section 221, "Damage on her over all the kills"). A one-at-a-time kill keeps its span of
      Get-DoraContactSpans. A kill in packs is pinned by its guid: from the first hit of its name at or after the start of its last episode of attacks at her before the kill (Get-DoraAttacksAtHer)
      to the kill. A hit line names the kind, not the creature, so the damage is pooled: every hit of the name inside a span and not a span's own first hit, over the spans' seconds summed, which is
      one creature's damage a second when every creature of the name is in a span of its own for all its time on her. So a kill in packs is left out, and counted, when it has no guid (no loot line
      names it), and when its span meets a part of an episode of another creature of its name on her that no span of that creature covers (Get-DoraUncovered): all of the episode when it has no
      span (one she did not kill, a kill left out, or one whose kill has no guid), else the part before its span, a lone kill's attacks during an earlier kill before her first cast at it among them.
      An episode the client did not close reaches ForgetSeconds past its last attack, and none reaches past the creature's kill; a part with no hit of the name in it dealt no damage there and
      leaves out none. The test repeats until no kill meets one. A kill
      in packs never read attacking her, or with no hit of its name from the start of its episode to the kill, has no span (Untouched counts them), as a lone kill with no hit has none.
      @{ Spans (seconds: the lone kills', then the packs', each in kill order); Dealt; Seconds; Alone; Packs; LeftOut (reason to count); Untouched }.
    #>
    param($Kills, $Hits, [string] $Kind, $Lines, [string] $Self = '')
    $solo = Get-DoraContactSpans -Kills @($Kills | Where-Object { $_.Solo -and $null -ne $_.Began -and $_.At -gt $_.Began }) -Hits $Hits -Kind $Kind
    $named = @($Hits | Where-Object { $_.Name -eq $Kind } | Sort-Object { $_.At })
    $episodes = Get-DoraAttacksAtHer -Lines $Lines -Kind $Kind -Self $Self
    $left = [ordered]@{}
    $untouched = 0
    $pack = [Collections.Generic.List[object]]::new()
    $killAt = @{}; foreach ($k in @($Kills)) { if ($k.Guid) { $killAt[$k.Guid] = $k.At } }
    foreach ($k in @($Kills | Where-Object { -not $_.Solo } | Sort-Object { $_.At })) {
        if (-not $k.Guid) { $left['no guid (no loot line names the kill)'] = 1 + [int]$left['no guid (no loot line names the kill)']; continue }
        $mine = @(if ($episodes.ContainsKey($k.Guid)) { $episodes[$k.Guid] | Where-Object { $_.From -le $k.At } })
        if ($mine.Count -eq 0) { $untouched++; continue }
        $from = $mine[-1].From
        $first = @($named | Where-Object { $_.At -ge $from -and $_.At -le $k.At }) | Select-Object -First 1
        if ($null -eq $first) { $untouched++; continue }
        $pack.Add(@{ From = $first; To = $k.At; Guid = $k.Guid })
    }
    $beside = 'beside a creature of its name on her with no span'
    do {
        $own = @{}; foreach ($w in @($solo.Windows) + @($pack)) { if ($w.Guid) { $own[$w.Guid] = @(if ($own.ContainsKey($w.Guid)) { $own[$w.Guid] }) + @($w) } }
        $loose = @(foreach ($g in $episodes.Keys) {
                foreach ($e in $episodes[$g]) {
                    $to = if ($e.Closed) { $e.To } else { $e.To.AddSeconds($script:ForgetSeconds) }
                    if ($killAt.ContainsKey($g) -and $killAt[$g] -lt $to) { $to = $killAt[$g] }
                    foreach ($piece in @(Get-DoraUncovered -From $e.From -To $to -Spans @(if ($own.ContainsKey($g)) { $own[$g] }))) {
                        if (@($named | Where-Object { ($_.At -gt $piece.From -or ($_.At -eq $piece.From -and -not $piece.OpenFrom)) -and ($_.At -lt $piece.To -or ($_.At -eq $piece.To -and -not $piece.OpenTo)) }).Count -gt 0) { @{ From = $piece.From; To = $piece.To; Guid = $g } }
                    }
                }
            })
        $drop = @($pack | Where-Object { $w = $_; @($loose | Where-Object { $_.Guid -ne $w.Guid -and $_.From -le $w.To -and $_.To -ge $w.From.At }).Count -gt 0 })
        foreach ($w in $drop) { $null = $pack.Remove($w); $left[$beside] = 1 + [int]$left[$beside] }
    } while ($drop.Count -gt 0)
    $windows = @($solo.Windows) + @($pack)
    $starts = [Collections.Generic.HashSet[object]]::new(); foreach ($w in $windows) { $null = $starts.Add($w.From) }
    $dealt = 0.0
    foreach ($h in $named) {
        if ($starts.Contains($h)) { continue }
        if (@($windows | Where-Object { $h.At -ge $_.From.At -and $h.At -le $_.To }).Count -gt 0) { $dealt += $h.Damage }
    }
    $spans = @($windows | ForEach-Object { ($_.To - $_.From.At).TotalSeconds })
    return @{ Spans = $spans; Dealt = $dealt; Seconds = (@($spans) | Measure-Object -Sum).Sum; Alone = @($solo.Windows).Count; Packs = $pack.Count; LeftOut = $left; Untouched = $untouched }
}

function Get-DoraSimDamage {
    <#
      The simulator's damage on her over -Spans: 'fight-sim matchup <wcid>' with -Her, --in-hand -InHand, -Options and --contact-spans -Spans, read from its 'as the live measure reads it' line. A
      second call beside the kind's own, so that its other columns stay as they were. @{ DmgS ('' when the simulator refused --contact-spans or printed no such line); Words }.
    #>
    param([double[]] $Spans, [string] $Wcid, [scriptblock] $Sim, [string[]] $Her, [string] $InHand = '', $Options = $null)
    $opts = [ordered]@{}
    if ($Options) { foreach ($key in @($Options.Keys)) { $opts[$key] = $Options[$key] } }
    $opts['--contact-spans'] = (@($Spans | ForEach-Object { Format-DoraNumber $_ '0.00' }) -join ',')
    $base = @('matchup', $Wcid) + @($Her) + $(if ($InHand) { @('--in-hand', $InHand) } else { @() })
    $call = Invoke-DoraSim -Sim $Sim -Base $base -Options $opts
    $how = "fight-sim matchup $(@($call.Args | Select-Object -Skip 1) -join ' ')$(Get-DoraRefusedWords $call.Refused)"
    if (@($call.Refused) -contains '--contact-spans') { return @{ DmgS = ''; Words = "not read: $how" } }
    if ($call.Text -match 'as the live measure reads it: ([\d.]+) health a second') { return @{ DmgS = $Matches[1]; Words = "$how, its 'as the live measure reads it' line" } }
    return @{ DmgS = ''; Words = "not read: $how printed no 'as the live measure reads it' line" }
}

function Get-DoraStratified {
    <#
      Seconds a kill one at a time, post-stratified on her bolts at the kill's guid (BoltsAt): the sum over each count k of the share of -All (the kind's timed kills) with k bolts times the mean
      seconds of the -Solo kills with k. A count no -Solo kill has is filled from the nearest count that has one (the lower on a tie): its mean seconds a bolt times k. Returns @{ Seconds (or $null);
      Words; Filled } or $null seconds when -Solo is empty. Her other casts at it (an opener, Harm Other, drains) are not the stratum: how many she needs follows her vitals and the pull's distance,
      which packs change, while her bolts follow the creature's health against her damage and its resists ("Seconds a kill, stratified" in docs/session.md section 221).
    #>
    param($All, $Solo)
    $all = @($All); $solo = @($Solo)
    if ($all.Count -eq 0 -or $solo.Count -eq 0) { return @{ Seconds = $null; Words = 'no one-at-a-time kill to stratify'; Filled = 0 } }
    $means = @{}
    foreach ($g in ($solo | Group-Object { [int]$_.BoltsAt })) { $means[[int]$g.Name] = (@($g.Group | ForEach-Object { ($_.At - $_.Began).TotalSeconds }) | Measure-Object -Average).Average }
    $known = @($means.Keys | Sort-Object)
    $sum = 0.0; $parts = @(); $filled = 0
    foreach ($g in ($all | Group-Object { [int]$_.BoltsAt } | Sort-Object { [int]$_.Name })) {
        $k = [int]$g.Name
        $share = $g.Count / $all.Count
        $soloCount = @($solo | Where-Object { [int]$_.BoltsAt -eq $k }).Count
        if ($means.ContainsKey($k)) { $s = $means[$k]; $parts += [string]::Format($script:Invariant, '{0}: {1}/{2}, {3} one at a time, {4:0.00} s', $k, $g.Count, $all.Count, $soloCount, $s) }
        else {
            $near = @($known | Sort-Object { [Math]::Abs($_ - $k) }, { $_ })[0]
            $filled++
            if ($near -gt 0 -and $k -gt 0) {
                $s = $means[$near] / $near * $k
                $parts += [string]::Format($script:Invariant, '{0}: {1}/{2}, none one at a time, filled {3:0.00} s (count {4}''s {5:0.00} s a bolt x {0})', $k, $g.Count, $all.Count, $s, $near, $means[$near] / $near)
            }
            else {
                # No bolt on one side (a kill by her drains or opener alone): nothing to scale by, so the nearest count's seconds stand as they are.
                $s = $means[$near]
                $parts += [string]::Format($script:Invariant, '{0}: {1}/{2}, none one at a time, filled {3:0.00} s (count {4}''s seconds)', $k, $g.Count, $all.Count, $s, $near)
            }
        }
        $sum += $share * $s
    }
    return @{ Seconds = $sum; Words = $parts -join '; '; Filled = $filled }
}

function Read-FightSimHealed {
    <#
      The 'WITH HER HEALS' table's '1 on her' row of 'fight-sim matchup' and its 'her casts a fight' entry: @{ S (its s to clear, '' when '-'); Casts (her casts at the creature a fight: bolts, health
      drains, stamina drains and openers; her Heal Self and presses are cast at herself); Parts; Why ('' when both were read) }.
    #>
    param([string] $Text)
    $out = @{ S = ''; Casts = ''; Parts = ''; Why = '' }
    $lines = @($Text -split "`r?`n")
    $at = -1
    for ($i = 0; $i -lt $lines.Count; $i++) { if ($lines[$i] -like 'WITH HER HEALS*') { $at = $i; break } }
    if ($at -lt 0) { $out.Why = "it printed no 'WITH HER HEALS' table"; return $out }
    for ($i = $at + 1; $i -lt $lines.Count; $i++) {
        if ($lines[$i] -match '^\s+1 on her\s+[\d.]+ %\s+[\d.]+ %\s+[\d.]+ %\s+\S+\s+\S+\s+\S+\s+\S+\s+(\S+)') { $clear = $Matches[1]; if ($clear -match '^[\d.]+$') { $out.S = $clear }; break }
    }
    if ($Text -match '1 on her: ([\d.]+) bolts, [\d.]+ heals \([^)]*\), [\d.]+ presses, ([\d.]+) stamina drains, ([\d.]+) openers; of the bolts [\d.]+ war shapes, of the heals ([\d.]+) health drains') {
        $b = [double]::Parse($Matches[1], $script:Invariant); $sd = [double]::Parse($Matches[2], $script:Invariant); $o = [double]::Parse($Matches[3], $script:Invariant); $hd = [double]::Parse($Matches[4], $script:Invariant)
        $out.Casts = Format-DoraNumber ($b + $hd + $sd + $o) '0.00'
        $out.Parts = [string]::Format($script:Invariant, 'bolts {0}, health drains {1}, stamina drains {2}, openers {3}', $Matches[1], $Matches[4], $Matches[2], $Matches[3])
    }
    $missing = @($(if (-not $out.S) { "its '1 on her' row's s to clear" }), $(if (-not $out.Casts) { "its '1 on her: ... health drains' casts" }) | Where-Object { $_ })
    if ($missing.Count -gt 0) { $out.Why = "it printed no $($missing -join ' and no ')" }
    return $out
}

function Get-DoraHealedKill {
    <#
      The simulator's lone kill played with her heals from her vitals at the start of each of -Kills (one at a time; each kill's Start, the decision at her first cast): 'fight-sim matchup <wcid>' with
      -Her, --in-hand -InHand, -Options and '--starts H/S/M,...', read by Read-FightSimHealed. A second call beside the kind's own, so that its other columns stay from her full vitals. @{ S; Casts; Words },
      or $null when no kill has a start.
    #>
    param($Kills, [string] $Wcid, [scriptblock] $Sim, [string[]] $Her, [string] $InHand = '', $Options = $null)
    $with = @(@($Kills) | Where-Object { $null -ne $_.Began -and $null -ne $_.Start })
    if ($with.Count -eq 0) { return $null }
    $starts = (@($with | ForEach-Object { "$($_.Start.Health.Now)/$($_.Start.Stamina.Now)/$($_.Start.Mana.Now)" })) -join ','
    $opts = [ordered]@{}
    if ($Options) { foreach ($key in @($Options.Keys)) { $opts[$key] = $Options[$key] } }
    $opts['--starts'] = $starts
    $base = @('matchup', $Wcid) + @($Her) + $(if ($InHand) { @('--in-hand', $InHand) } else { @() })
    $call = Invoke-DoraSim -Sim $Sim -Base $base -Options $opts
    if (@($call.Refused) -contains '--starts') { return @{ S = ''; Casts = ''; Words = "sim_s_a_kill_healed, sim_casts_a_kill_healed: not read$(Get-DoraRefusedWords $call.Refused)" } }
    $read = Read-FightSimHealed $call.Text
    $words = "sim_s_a_kill_healed, sim_casts_a_kill_healed: fight-sim matchup $(@($call.Args | Select-Object -Skip 1) -join ' ')$(Get-DoraRefusedWords $call.Refused), its 'WITH HER HEALS' row '1 on her' (s to clear) and its casts at the creature a fight ($(if ($read.Parts) { $read.Parts } else { 'not read' })), each fight from the next of her vitals at the first cast of the $($with.Count) of $(@($Kills).Count) one-at-a-time kills that give them ($(@($with | Where-Object { $_.Start['From'] -ne 'emergency' }).Count) from the decide line that picked it, '| mage health h/H, mana m/M, stamina s/S'; $(@($with | Where-Object { $_.Start['From'] -eq 'emergency' }).Count) the emergency's, with no decide line: health and mana from its 'emergency: potion: ... at health h of H (...), mana m' line, stamina from the latest 'vitals policy: ... stamina s/S' line), report-only"
    if ($read.Why) { $words += "; $($read.Why)" }
    return @{ S = $read.S; Casts = $read.Casts; Words = $words }
}

function Get-DoraCastsByWords {
    <# Her casts at the kills' guids a kill, by kind (each kill's CastsBy), over -Over and, when given, over -Solo (the one-at-a-time kills), as the source's words. #>
    param($Over, $Solo)
    $labels = 'bolt', 'opener', 'harm', 'drain', 'stamina drain'
    function Get-Means($Kills) {
        $k = @($Kills | Where-Object { $null -ne $_ })
        return (@(foreach ($label in $labels) { [string]::Format($script:Invariant, '{0} {1:0.00}', $label, (@($k | ForEach-Object { $_.CastsBy[$label] }) | Measure-Object -Sum).Sum / $k.Count) }) -join ', ')
    }
    $over = @($Over | Where-Object { $null -ne $_ }); $solo = @($Solo | Where-Object { $null -ne $_ })
    if ($over.Count -eq 0) { return 'her casts at it by kind: no timed kill' }
    $words = "her casts at it a kill by kind, over the same kills: $(Get-Means $over)"
    if ($solo.Count -gt 0) { $words += "; over its $($solo.Count) one-at-a-time kills: $(Get-Means $solo)" }
    return $words
}

function Get-DoraSimGivenWords {
    <# What the simulator was given beyond her and the line in hand, read from the command its call names (-How, Resolve-DoraKind's Why); -Pack names the options only a pack is given. #>
    param([string] $How, [switch] $Pack)
    $options = @('--distance', '--hands-wait', '--send-wait', '--cast-overhead') + $(if ($Pack) { @('--switch-degrees', '--start-health', '--start-stamina', '--start-mana') } else { @() })
    $given = @(foreach ($o in $options) {
            if ($How -match "$o (-?[\d.]+)") { "$o $($Matches[1])" } elseif ($How -match "refused [^(]*$o") { "no $o (refused)" } else { "no $o (not measured)" }
        })
    return "the simulator was given $($given -join ', '); no --turn-degrees: her heading before the cast is not in the logs, and the time from the turn order to the cast holds the windup and gesture as well as the turn"
}

function Resolve-DoraKindOnce {
    <# Resolve-DoraKind, asked once a kind, line in hand and options: -Resolved holds the reads already made, by all three. #>
    param([string] $Kind, $Run, [scriptblock] $Sim, [scriptblock] $PlacedOf, [string[]] $Her, [hashtable] $Resolved, [string] $InHand = '', $Options = $null)
    $key = "$Kind|$InHand|$(if ($Options) { (@(foreach ($o in $Options.Keys) { "$o $($Options[$o])" }) -join ' ') })"
    if ($null -ne $Resolved -and $Resolved.ContainsKey($key)) { return $Resolved[$key] }
    $r = Resolve-DoraKind -Kind $Kind -Sim $Sim -PlacedOf $PlacedOf -Landblock $Run.Landblock -Her $Her -InHand $InHand -Options $Options
    if ($null -ne $Resolved) { $Resolved[$key] = $r }
    return $r
}

function Get-DoraElements {
    <# -Elements when given, else 'fight-sim elements' read through -Sim. #>
    param([scriptblock] $Sim, $Elements)
    if ($null -ne $Elements) { return @($Elements) }
    return @(Read-FightSimElements ([string](& $Sim @('elements'))))
}

function Get-DoraKindRows {
    <#
      The kinds.csv rows of a run: for each creature kind she killed in the hunt, one row of its kills one at a time and one of its kills in packs (Get-DoraCrowdKills), each only when it has kills.
      The simulator is asked once a kind, when the kind has at least 3 kills in all, with --in-hand the line in hand most often when she began its kills (Get-DoraInHand at each kill's first cast,
      its death line when that is not known) and its first casts' options (Get-DoraFirstCastOptions). The one-at-a-time row's live_s_a_kill_strat (Get-DoraStratified), live_casts_a_kill and live_bolts_a_kill stand for all the kind's
      timed kills. -Kills takes Get-DoraCrowdKills' list when the caller has it; -Resolved keeps the kinds' reads for Get-DoraPackRows; -Elements is Read-FightSimElements' list, read through -Sim when
      not given.
    #>
    param($Run, [scriptblock] $Sim, [scriptblock] $PlacedOf, [string[]] $Her = @('--her', 'Dora'), $Kills = $null, [hashtable] $Resolved = $null, $Elements = $null)
    $kills = if ($null -ne $Kills) { @($Kills) } else { @(Get-DoraCrowdKills $Run) }
    $hunt = @(Get-DoraHuntLines $Run)
    $hits = @(Get-DoraHitsOnHer $hunt)
    $pairs = @(Get-DoraReleasePairs $hunt)
    $oneCasts = @{}
    $changes = $null
    $rows = @()
    foreach ($group in ($kills | Group-Object { $_.Kind } | Sort-Object { -$_.Count }, Name)) {
        $r = $null
        $inHandWords = ''
        $first = Get-DoraFirstCastOptions -Kills @($group.Group | Where-Object { $null -ne $_.Began }) -What "its $(@($group.Group | Where-Object { $null -ne $_.Began }).Count) kills with a first cast"
        $openWords = $first.Words
        $guids = @{}; foreach ($k in $group.Group) { if ($k.Guid -and $null -ne $k.Began) { $guids[$k.Guid] = $true } }
        $overhead = @{ Seconds = $null; Words = 'live_cast_overhead_s: not measured (the kind has under 3 kills, so no simulator)' }
        if ($group.Count -ge $script:SimKillFloor) {
            $overhead = Get-DoraCastOverhead -Pairs @($pairs | Where-Object { $guids.ContainsKey($_.Guid) }) -Sim $Sim -Her $Her -Cache $oneCasts
            if ($null -ne $overhead.Seconds) { $first.Columns.live_cast_overhead_s = Format-DoraNumber $overhead.Seconds '0.000'; $first.Options['--cast-overhead'] = $first.Columns.live_cast_overhead_s }
        }
        $openWords += "; $($overhead.Words)"
        if ($group.Count -ge $script:SimKillFloor) {
            if ($null -eq $changes) { $changes = @(Get-DoraLineChanges -Run $Run -Elements (Get-DoraElements -Sim $Sim -Elements $Elements)) }
            $inHand = Get-DoraInHand -Changes $changes -Times @($group.Group | ForEach-Object { if ($null -ne $_.Began) { $_.Began } else { $_.At } })
            $inHandWords = Get-DoraInHandWords $inHand "its $($group.Count) kills (her first cast at each, its death line when that is not known)"
            # The spans of live_dmg_s_alone, so that the simulator reads its own attacks over them as the measure reads the log (docs/fight-sim.md, "Damage on her as the measure reads it"); the
            # spans over all the kills get a second call below.
            $contact = Get-DoraContactSpans -Kills @($group.Group | Where-Object { $_.Solo -and $null -ne $_.Began -and $_.At -gt $_.Began }) -Hits $hits -Kind $group.Name
            if ($contact.Spans.Count -gt 0) { $first.Options['--contact-spans'] = (@($contact.Spans | ForEach-Object { Format-DoraNumber $_ '0.00' }) -join ',') }
            $r = Resolve-DoraKindOnce -Kind $group.Name -Run $Run -Sim $Sim -PlacedOf $PlacedOf -Her $Her -Resolved $Resolved -InHand $(if ($inHand) { $inHand.Element } else { '' }) -Options $first.Options
        }
        $allContact = Get-DoraAllContact -Kills $group.Group -Hits $hits -Kind $group.Name -Lines $hunt -Self $Run.Self
        $simAll = $null
        if ($r -and $r.Sim -and -not $r.Shared -and $allContact.Packs -gt 0) { $simAll = Get-DoraSimDamage -Spans $allContact.Spans -Wcid $r.Wcid -Sim $Sim -Her $Her -InHand $(if ($inHand) { $inHand.Element } else { '' }) -Options $first.Options }
        $healed = $null
        if ($r -and $r.Sim) { $healed = Get-DoraHealedKill -Kills @($group.Group | Where-Object { $_.Solo }) -Wcid $r.Wcid -Sim $Sim -Her $Her -InHand $(if ($inHand) { $inHand.Element } else { '' }) -Options $first.Options }
        $allTimed = @($group.Group | Where-Object { $null -ne $_.Began -and $_.At -gt $_.Began })
        foreach ($crowd in 'one at a time', 'packs') {
            $mine = @($group.Group | Where-Object { $_.Solo -eq ($crowd -eq 'one at a time') })
            if ($mine.Count -eq 0) { continue }
            $row = [ordered]@{}
            foreach ($c in ($script:KindsHeader -split ',')) { $row[$c] = '' }
            $row.ground = $Run.Ground; $row.kind = $group.Name; $row.crowd = $crowd; $row.kills = "$($mine.Count)"
            $row.on_her_max = "$((@($mine | ForEach-Object { $_.OnHer }) | Measure-Object -Maximum).Maximum)"
            $timed = @($mine | Where-Object { $null -ne $_.Began -and $_.At -gt $_.Began })
            $row.timed_kills = "$($timed.Count)"
            if ($timed.Count -gt 0) { $row.live_s_a_kill = Format-DoraNumber ((@($timed | ForEach-Object { ($_.At - $_.Began).TotalSeconds }) | Measure-Object -Average).Average) '0.0' }
            foreach ($c in $first.Columns.Keys) { $row[$c] = $first.Columns[$c] }
            $spell = @($mine | ForEach-Object { $_.Bolts } | Where-Object { $_ } | Group-Object | Sort-Object { -$_.Count }, Name | Select-Object -First 1)
            if ($spell.Count -gt 0) { $row.her_spell = $spell[0].Name }
            $source = "tag $($Run.Tag); $crowd (one at a time: timed, and from her first cast at it to its death no other living creature's guid named in any line but the [objects] view lines and the [session] acknowledgements (a creature's guid: one she cast at, a target or decide line's, or one beside the name of a kind she killed or that hit her, quoted or not; living: its kill line not before her first cast at this one), no other kind's hit and at most one '<n> attacker(s)' in the $($script:WindowSeconds) s before; every other kill in packs); the kill lines, a pair of one N within 2 s counted once"
            $source += "; live_s_a_kill: from her first fight cast at the guid the kill's loot line names to the kill line, over the $($timed.Count) of $($mine.Count) kills that have both; her_spell: the bolt she first-tried most at them; $openWords"
            # Her casts at the kill's guid: the try lines of 'fight bolt' (bolts and their shapes: blast, volley, streak), 'opener', 'harm', 'drain' and 'stamina drain' at it, a fizzle's and a resist's
            # second try each one more, as fight-sim counts cast attempts. The one-at-a-time row counts them over all the kind's timed kills, the population its stratified seconds stand for.
            $over = if ($crowd -eq 'one at a time') { $allTimed } else { $timed }
            if ($over.Count -gt 0) {
                $row.live_casts_a_kill = Format-DoraNumber ((@($over | ForEach-Object { $_.CastsAt }) | Measure-Object -Average).Average) '0.00'
                $row.live_bolts_a_kill = Format-DoraNumber ((@($over | ForEach-Object { $_.BoltsAt }) | Measure-Object -Average).Average) '0.00'
            }
            $source += "; live_casts_a_kill: her try lines (fight bolt, opener, harm, drain, stamina drain) at the kill's guid, over $(if ($crowd -eq 'one at a time') { "all $($over.Count) timed kills of the kind, one at a time and in packs" } else { "this row's $($over.Count) timed kills" }); live_bolts_a_kill: the 'fight bolt' ones among them (her bolts and their shapes), what sim_casts_a_kill counts"
            $source += "; " + (Get-DoraCastsByWords -Over $over -Solo $(if ($crowd -eq 'one at a time') { $timed } else { @() }))
            if ($crowd -eq 'one at a time') {
                $strat = Get-DoraStratified -All $allTimed -Solo $timed
                if ($null -ne $strat.Seconds) { $row.live_s_a_kill_strat = Format-DoraNumber $strat.Seconds '0.0' }
                $source += "; live_s_a_kill_strat: post-stratified on her bolts at the kill's guid (live_bolts_a_kill's count; her other casts at it follow her vitals and the pull's distance, which packs change), each count's share of the kind's $($allTimed.Count) timed kills times the mean seconds of its one-at-a-time kills ($($strat.Words))$(if ($strat.Filled -gt 0) { "; $($strat.Filled) count(s) with no one-at-a-time kill filled from the nearest count that has one, the lower on a tie: its seconds a bolt times the count" })"
            }
            if ($crowd -eq 'one at a time') {
                $contact = Get-DoraContactSpans -Kills $timed -Hits $hits -Kind $group.Name
                if ($contact.Seconds -gt 0) { $row.live_dmg_s_alone = Format-DoraNumber ($contact.Dealt / $contact.Seconds) '0.00' }
                $row.live_dmg_spans_alone = "$($contact.Spans.Count)"
                $source += "; live_dmg_s_alone, in contact: over the $($contact.Spans.Count) one-at-a-time kills with one or more of its hits, the damage after its first hit ($(Format-DoraNumber $contact.Dealt)) over the seconds from its first hit to the kill ($(Format-DoraNumber $contact.Seconds '0.0')); melee and missile from the 'hit:' lines, spells from the Magic lines '<name> <verb> you for N points with <spell>.'"
                $leftOut = [int](@($allContact.LeftOut.Values) | Measure-Object -Sum).Sum
                if ($r -and $r.Shared) {
                    $row.live_dmg_s = $row.live_dmg_s_alone; $row.live_dmg_spans = $row.live_dmg_spans_alone
                    $source += "; live_dmg_s: live_dmg_s_alone; over all its kills refused: $($group.Name) names $($r.Shared) placed in 0x$($Run.Landblock), and a hit line names the kind, not the weenie"
                }
                else {
                    if ($allContact.Seconds -gt 0) { $row.live_dmg_s = Format-DoraNumber ($allContact.Dealt / $allContact.Seconds) '0.00' }
                    $row.live_dmg_spans = "$($allContact.Spans.Count)"; $row.live_dmg_left_out = "$leftOut"
                    $source += "; live_dmg_s, over all its kills in contact: $($allContact.Spans.Count) spans, $($allContact.Alone) alone (live_dmg_s_alone's) and $($allContact.Packs) in packs, each pack kill from the first hit of its name at or after its last episode's first attack at her (the self-defence lines 'swings at the mage', 'attacked (', 'the notice is its'$(if ($Run.Self) { ", the wire trace's 'sticky=0x$($Run.Self)'" }) naming its guid) to the kill; the damage of its name's hits inside the spans and not a span's first ($(Format-DoraNumber $allContact.Dealt)) over the spans' seconds ($(Format-DoraNumber $allContact.Seconds '0.0')); $(@($group.Group | Where-Object { -not $_.Solo }).Count) kills in packs: $($allContact.Packs) with a span, $($allContact.Untouched) never on her or with no hit of its name, $leftOut left out$(if ($leftOut -gt 0) { " (" + (@($allContact.LeftOut.Keys | ForEach-Object { "$_ x$($allContact.LeftOut[$_])" }) -join ', ') + ')' })"
                }
            }
            else { $source += "; live_dmg_s not measured in packs: the kind's kills in packs are in the one-at-a-time row's live_dmg_s" }
            if ($group.Count -lt $script:SimKillFloor) { $source += "; not simulated ($($group.Count) kills)" }
            elseif ($r.Sim) {
                $row.kind = "$($group.Name) ($($r.Wcid))"
                $row.sim_spell = $r.Sim.Spell
                $row.sim_casts_a_kill = $r.Sim.CastsAKill; $row.sim_s_a_kill = $r.Sim.SAKill; $row.sim_s_a_kill_all_in = $r.Sim.SAKillAllIn; $row.sim_dmg_s_1 = $r.Sim.DmgS1
                if ($crowd -eq 'one at a time') {
                    $row.sim_dmg_s_1_alone = $r.Sim.DmgS1
                    if ($simAll) { $row.sim_dmg_s_1 = $simAll.DmgS }
                }
                $row.sim_xp_h_1 = $r.Sim.XpH1; $row.sim_death_1_pct = $r.Sim.Death1
                $mineRow = @($r.Sim.Rows | Where-Object { $_.Name -eq $row.her_spell }) | Select-Object -First 1
                if ($mineRow) { $row.sim_s_a_kill_her_spell = $mineRow.S }
                if ($r.Sim.NoPick) { $source += "; sim_spell, sim_casts_a_kill and sim_s_a_kill not read: $($r.Sim.NoPick)" }
                $source += "; $($r.Why); $inHandWords; $(Get-DoraSimGivenWords $r.Why); sim_spell, sim_casts_a_kill, sim_s_a_kill: the row of its 'her bolt here' pick (seconds without the mana's recovery); sim_s_a_kill_her_spell: the row of her_spell, $(if ($mineRow) { 'in its table' } else { 'not in its table' }); sim_s_a_kill_all_in: the pick's 'all in' (with the mana's recovery); sim_dmg_s_1$(if ($crowd -eq 'one at a time') { '_alone' }): $(if ($first.Options.Contains('--contact-spans')) { "its 'as the live measure reads it' line: its attacks over the spans of live_dmg_s_alone (--contact-spans), each from the first damage line of a fight begun in contact" } else { "its 'all together' line, a fight begun in contact" })$(if ($crowd -eq 'one at a time') { "; sim_dmg_s_1: $(if ($simAll) { "over the spans of live_dmg_s, $($simAll.Words)" } else { "sim_dmg_s_1_alone (live_dmg_s rests on the same spans$(if ($r.Shared) { ', refused over all its kills' }))" })" }); xp_h_1 is killing alone (M xp/h), not a ground's rate"
                if ($crowd -eq 'one at a time' -and $healed) {
                    $row.sim_s_a_kill_healed = $healed.S; $row.sim_casts_a_kill_healed = $healed.Casts
                    $source += "; $($healed.Words)"
                }
            }
            else { $source += "; $($r.Why)" }
            $row.source = $source
            $rows += $row
        }
    }
    return $rows
}

function Get-DoraRetreatRows {
    <#
      The retreats.csv rows of a run: one a retreat ('retreat: taken from', 'retreat: taken for mana from') or death in the hunt, with the simulator's pack when every kind named on her resolves, asked
      with --in-hand the line in hand at the retreat's line; -Elements as Get-DoraKindRows takes it.
    #>
    param($Run, [scriptblock] $Sim, [scriptblock] $PlacedOf, [string[]] $Her = @('--her', 'Dora'), $Elements = $null)
    $hunt = Get-DoraHuntLines $Run
    $changes = $null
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
                if ($n -match '^(Corpse|Treasure) of ') { continue }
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
            if ($null -eq $changes) { $changes = @(Get-DoraLineChanges -Run $Run -Elements (Get-DoraElements -Sim $Sim -Elements $Elements)) }
            $inHand = Get-DoraInHand -Changes $changes -Times @($l.At)
            $element = if ($inHand) { $inHand.Element } else { '' }
            $pack = @(); $why = ''
            foreach ($k in $named) {
                $r = Resolve-DoraKind -Kind $k.Name -Sim $Sim -PlacedOf $PlacedOf -Landblock $Run.Landblock -Her $Her -InHand $element
                if (-not $r.Sim) { $why = "$($k.Name): $($r.Why)"; break }
                $pack += "$($r.Wcid)x$($k.Count)"
            }
            if ($why) { $source += "; not simulated: $why" }
            else {
                $packArgs = @($Her) + $(if ($element) { @('--in-hand', $element) } else { @() })
                $read = Read-FightSimPack ([string](& $Sim (@('matchup', '--pack', ($pack -join ',')) + $packArgs))) $count
                $row.sim_pack_death_pct = $read.Death; $row.sim_pack_fight_s = $read.FightS
                $source += "; fight-sim matchup --pack $($pack -join ',') $($packArgs -join ' '), WITH HER HEALS row $count at once; $(Get-DoraInHandWords $inHand 'the retreat''s line')"
            }
        }
        $row.source = $source
        $rows += $row
    }
    return $rows
}

function Get-DoraEngagements {
    <#
      The hunt's pack kills grouped into engagements (docs/session.md section 221, "Packs"): @{ Kills; Opening; Start (or $null); End; ClearS (or $null); Ended; Damage (or $null) }. Kills are taken in
      the order they died. A pack kill joins the engagement before it unless a lull line (LullPattern) or a one-at-a-time kill lies between the two deaths; then a new one opens at the last such
      line, or at that kill's death. Start is her first fight cast, after the opening, at a creature that died in it; the engagement is timed only when every kill in it has such a cast and none of
      them was cast at between the last lull line and the opening. Ended is 'retreat' or 'death' when the first lull line after its last kill, before the next kill, is a retreat or a death line;
      else 'cleared'. Damage is the hits on her from Start to the last kill. Opened is the decision that picked the cast at Start (Find-DoraDecision: her vitals), or $null; First is that cast's
      distance and waits as Get-DoraKills reads a kill's first cast.
    #>
    param($Run, $Kills)
    $hunt = @(Get-DoraHuntLines $Run)
    $hits = @(Get-DoraHitsOnHer $hunt)
    # A retreat ends the fight station first: its 'den-fight ended' line is the line just before the retreat's (the live logs of 2026-12-03), and the retreat's line is the one that closes.
    $lulls = @(for ($i = 0; $i -lt $hunt.Count; $i++) {
            if ($hunt[$i].Text -notmatch $script:LullPattern) { continue }
            if ($hunt[$i].Text -match 'station den-fight ended' -and $i + 1 -lt $hunt.Count -and $hunt[$i + 1].Text -match '^retreat: taken|^autopilot death:') { continue }
            $hunt[$i]
        })
    $decisions = Get-DoraDecisions $hunt
    $casts = @{}
    $tries = @{}
    for ($i = 0; $i -lt $hunt.Count; $i++) {
        $l = $hunt[$i]
        if ($l.Text -match $script:CastPattern) {
            $g = $Matches[1].ToUpperInvariant()
            if (-not $tries.ContainsKey("$g|$($l.At.Ticks)")) { $tries["$g|$($l.At.Ticks)"] = $i }
            if (-not $casts.ContainsKey($g)) { $casts[$g] = [Collections.Generic.List[datetime]]::new() }
            $casts[$g].Add($l.At)
        }
    }
    $ordered = @($Kills | Sort-Object { $_.At })
    $out = [Collections.Generic.List[object]]::new()
    $close = {
        param($e, $nextAt)
        $e.End = $e.Kills[$e.Kills.Count - 1].At
        # A cast at one of its creatures after the last lull but before the opening (during a one-at-a-time kill) means the fight with it began earlier: its start is not known.
        $opening = $e.Opening
        $lull = @($lulls | Where-Object { $_.At -le $opening }) | Select-Object -Last 1
        $since = if ($lull) { $lull.At } else { $Run.From }
        $starts = [Collections.Generic.List[object]]::new()
        $early = 0
        foreach ($k in $e.Kills) {
            $mine = @(if ($k.Guid -and $casts.ContainsKey($k.Guid)) { $casts[$k.Guid] })
            $first = @($mine | Where-Object { $_ -ge $opening -and $_ -le $k.At })
            if ($first.Count -gt 0) { $starts.Add(@{ At = $first[0]; Guid = $k.Guid }) }
            $early += @($mine | Where-Object { $_ -ge $since -and $_ -lt $opening }).Count
        }
        if ($starts.Count -eq $e.Kills.Count -and $early -eq 0) {
            $head = @($starts | Sort-Object { $_.At })[0]
            $e.Start = $head.At
            $e.Opened = Find-DoraDecision $decisions $head.Guid $head.At
            $index = if ($tries.ContainsKey("$($head.Guid)|$($head.At.Ticks)")) { $tries["$($head.Guid)|$($head.At.Ticks)"] } else { -1 }
            $ends = if ($index -ge 0) { Get-DoraCastEnds -Lines $hunt -Index $index -Guid $head.Guid } else { $null }
            $e.First = @{ OpenM = $(if ($ends -and $null -ne $ends.FlightM) { $ends.FlightM } elseif ($e.Opened) { $e.Opened.M } else { $null }); OpenFlight = [bool]($ends -and $null -ne $ends.FlightM)
                HandsWait = $(if ($ends) { $ends.HandsWait } else { $null }); SendWait = $(if ($ends) { $ends.SendWait } else { $null }) }
            $e.ClearS = ($e.End - $e.Start).TotalSeconds
            $start = $e.Start; $end = $e.End
            $e.Damage = [long](@($hits | Where-Object { $_.At -ge $start -and $_.At -le $end } | ForEach-Object { $_.Damage }) | Measure-Object -Sum).Sum
        }
        $end = $e.End
        $closing = @($lulls | Where-Object { $_.At -gt $end -and $_.At -le $nextAt }) | Select-Object -First 1
        $e.Ended = if ($closing -and $closing.Text -match '^retreat: taken') { 'retreat' } elseif ($closing -and $closing.Text -match '^autopilot death:') { 'death' } else { 'cleared' }
        $out.Add($e)
    }
    $current = $null
    $prevAt = $Run.From
    foreach ($k in $ordered) {
        $after = $prevAt
        $between = @($lulls | Where-Object { $_.At -gt $after -and $_.At -le $k.At })
        if ($null -ne $current -and ($k.Solo -or $between.Count -gt 0)) { & $close $current $k.At; $current = $null }
        if (-not $k.Solo) {
            if ($null -eq $current) { $current = @{ Kills = [Collections.Generic.List[object]]::new(); Opening = $(if ($between.Count -gt 0) { $between[-1].At } else { $prevAt }); Start = $null; Opened = $null; First = $null; End = $null; ClearS = $null; Ended = ''; Damage = $null } }
            $current.Kills.Add($k)
        }
        $prevAt = $k.At
    }
    if ($null -ne $current) { & $close $current $Run.To }
    return @($out)
}

function Get-DoraComposition {
    <# An engagement's kinds and counts, by kind name: @(@{ Kind; Count }), and its words ('3x Grey Wisp, 2x Stone Golem'). #>
    param($Engagement)
    $parts = @($Engagement.Kills | Group-Object { $_.Kind } | Sort-Object Name | ForEach-Object { @{ Kind = $_.Name; Count = $_.Count } })
    return @{ Parts = $parts; Words = (($parts | ForEach-Object { "$($_.Count)x $($_.Kind)" }) -join ', ') }
}

function Get-DoraPackRows {
    <#
      The packs.csv rows of a run: one row a composition of its engagements (Get-DoraEngagements), the most seen first. The live clear seconds are over the engagements timed and cleared; the damage
      taken a pack over the same. The simulator is 'fight-sim matchup --pack "<wcid>x<n>,..."' with her as -Her gives her, read at its row of that many at once; each kind is resolved as
      Resolve-DoraKind does, once a kind (-Resolved). Both are asked with --in-hand the line in hand most often at the composition's engagements' starts (Get-DoraInHand at each Start, its opening
      when it is not timed); the pack also with the first cast's options (Get-DoraFirstCastOptions) over its engagements timed and cleared. The start vitals are written, not passed. -Elements as Get-DoraKindRows takes it.
    #>
    param($Run, [scriptblock] $Sim, [scriptblock] $PlacedOf, [string[]] $Her = @('--her', 'Dora'), $Kills = $null, [hashtable] $Resolved = $null, $Elements = $null)
    $kills = if ($null -ne $Kills) { @($Kills) } else { @(Get-DoraCrowdKills $Run) }
    if ($null -eq $Resolved) { $Resolved = @{} }
    $engagements = @(Get-DoraEngagements -Run $Run -Kills $kills)
    $hunt = @(Get-DoraHuntLines $Run)
    $pairs = @(Get-DoraReleasePairs $hunt)
    $oneCasts = @{}
    # The switch is measured once a run, over all its pack engagements timed and cleared: a composition has too few switches alone.
    $windows = @($engagements | Where-Object { $_.Ended -eq 'cleared' -and $null -ne $_.ClearS } | ForEach-Object { @{ From = $_.Start; To = $_.End } })
    $switch = Get-DoraSwitch -Lines $hunt -Windows $windows
    $turn = $null
    $switchWords = "live_switch_s: per run, over its $($windows.Count) pack engagements timed and cleared, the mean seconds from the turn order ('m6-live-position: order: the server turns the mage to <name> 0x<guid>') to the release at a creature other than her last cast's ($($switch.New) casts, $(Format-DoraNumber $switch.NewMean '0.000') s) less at the same one ($($switch.Same) casts, $(Format-DoraNumber $switch.SameMean '0.000') s)"

    $changes = @(if ($engagements.Count -gt 0) { Get-DoraLineChanges -Run $Run -Elements (Get-DoraElements -Sim $Sim -Elements $Elements) })
    $groups = [ordered]@{}
    foreach ($e in $engagements) {
        $c = Get-DoraComposition $e
        if (-not $groups.Contains($c.Words)) { $groups[$c.Words] = @{ Parts = $c.Parts; Engagements = [Collections.Generic.List[object]]::new() } }
        $groups[$c.Words].Engagements.Add($e)
    }
    $rows = @()
    foreach ($words in @($groups.Keys | Sort-Object { -$groups[$_].Engagements.Count }, { $_ })) {
        $g = $groups[$words]
        $row = [ordered]@{}
        foreach ($c in ($script:PacksHeader -split ',')) { $row[$c] = '' }
        $row.ground = $Run.Ground; $row.composition = $words
        $all = @($g.Engagements)
        $timed = @($all | Where-Object { $_.Ended -eq 'cleared' -and $null -ne $_.ClearS })
        $row.engagements = "$($all.Count)"
        $row.cleared = "$(@($all | Where-Object { $_.Ended -eq 'cleared' }).Count)"
        $row.retreats = "$(@($all | Where-Object { $_.Ended -eq 'retreat' }).Count)"
        $row.deaths = "$(@($all | Where-Object { $_.Ended -eq 'death' }).Count)"
        $row.timed_clears = "$($timed.Count)"
        if ($timed.Count -gt 0) {
            $seconds = @($timed | ForEach-Object { $_.ClearS } | Sort-Object)
            $row.live_clear_s_mean = Format-DoraNumber (($seconds | Measure-Object -Average).Average) '0.0'
            $mid = [int][Math]::Floor($seconds.Count / 2)
            $row.live_clear_s_median = Format-DoraNumber $(if ($seconds.Count % 2 -eq 1) { $seconds[$mid] } else { ($seconds[$mid - 1] + $seconds[$mid]) / 2 }) '0.0'
            $row.live_dmg_a_pack = Format-DoraNumber ((@($timed | ForEach-Object { $_.Damage }) | Measure-Object -Average).Average) '0.0'
        }
        # The engagement's start as the decision that picked her first cast read it: the target's distance, and her own points.
        $opened = @($timed | Where-Object { $null -ne $_.Opened } | ForEach-Object { $_.Opened })
        $first = Get-DoraFirstCastOptions -Kills @($timed | Where-Object { $null -ne $_.First } | ForEach-Object { $_.First }) -What "its $($timed.Count) engagements cleared and timed"
        $inside = @($pairs | Where-Object { $p = $_; @($timed | Where-Object { $p.At -ge $_.Start -and $p.At -le $_.End }).Count -gt 0 })
        $overhead = Get-DoraCastOverhead -Pairs $inside -Sim $Sim -Her $Her -Cache $oneCasts
        if ($null -ne $overhead.Seconds) { $first.Columns.live_cast_overhead_s = Format-DoraNumber $overhead.Seconds '0.000'; $first.Options['--cast-overhead'] = $first.Columns.live_cast_overhead_s }
        if ($null -ne $switch.Seconds) { $first.Columns.live_switch_s = Format-DoraNumber $switch.Seconds '0.000' }
        foreach ($c in $first.Columns.Keys) { $row[$c] = $first.Columns[$c] }
        $withVitals = @($opened | Where-Object { $null -ne $_.Health })
        $maxima = @()
        foreach ($v in 'Health', 'Stamina', 'Mana') {
            $median = Get-DoraMedian @($withVitals | ForEach-Object { $_.$v.Now })
            if ($null -ne $median) { $row["live_start_$($v.ToLowerInvariant())"] = Format-DoraNumber $median '0' }
            $tops = @($withVitals | ForEach-Object { $_.$v.Max } | Sort-Object -Unique)
            if ($tops.Count -gt 0) { $maxima += "$($v.ToLowerInvariant()) of $($tops -join ' or ')" }
        }
        $source = "tag $($Run.Tag); engagements of her pack kills (kills in the order they died, one engagement until a lull line or a one-at-a-time kill lies between two deaths: a corpse opened by the loot step, a walk not for self-defence, a rest line, a fight station's end, a retreat, a death)"
        $source += "; ended: the first lull line after its last kill is a retreat or a death; live clear seconds: from her first fight cast after the engagement opened at a creature that died in it, to the last kill, over the $($timed.Count) of $($all.Count) cleared and timed (every kill has a cast after the opening); live_dmg_a_pack: the 'hit:' and Magic damage lines on her over those seconds"
        foreach ($v in 'health', 'stamina', 'mana') { if ($row["live_start_$v"]) { $first.Options["--start-$v"] = $row["live_start_$v"] } }
        $source += "; $($first.Words); $($overhead.Words); $switchWords; live_start_health, _stamina, _mana: medians over the $($opened.Count) of those $($timed.Count) whose first cast has its '[fight] decide:' line (at most $($script:DecideSeconds) s before it; the same figures as the 'vitals policy:' line of that decision), her points '| mage health h/H, mana m/M, stamina s/S |'$(if ($maxima.Count -gt 0) { " ($($maxima -join ', '))" }), passed as --start-health, --start-stamina and --start-mana"
        $inHand = Get-DoraInHand -Changes $changes -Times @($all | ForEach-Object { if ($null -ne $_.Start) { $_.Start } else { $_.Opening } })
        $element = if ($inHand) { $inHand.Element } else { '' }
        $pack = @(); $why = ''
        foreach ($p in $g.Parts) {
            # Only the weenie is read here, so a read of the kind made with any line in hand or distance serves.
            $made = @($Resolved.Keys | Where-Object { $_.StartsWith("$($p.Kind)|", [StringComparison]::Ordinal) -and $Resolved[$_].Sim } | Sort-Object) | Select-Object -First 1
            $r = if ($made) { $Resolved[$made] } else { Resolve-DoraKindOnce -Kind $p.Kind -Run $Run -Sim $Sim -PlacedOf $PlacedOf -Her $Her -Resolved $Resolved -InHand $element }
            if (-not $r.Sim) { $why = "$($p.Kind): $($r.Why)"; break }
            $pack += "$($r.Wcid)x$($p.Count)"
        }
        if ($why) { $source += "; not simulated: $why" }
        else {
            $row.pack = $pack -join ','
            $count = ($g.Parts | ForEach-Object { $_.Count } | Measure-Object -Sum).Sum
            $packArgs = @($Her) + $(if ($element) { @('--in-hand', $element) } else { @() })
            if ($null -ne $switch.Seconds) {
                if ($null -eq $turn) { $turn = Get-DoraTurnRate -Sim $Sim -Her $Her -Wcid (@($pack)[0] -replace 'x\d+$', '') }
                if ($null -ne $turn -and $turn -gt 0) {
                    $row.live_switch_degrees = Format-DoraNumber ([Math]::Max(0.0, $switch.Seconds) / $turn * $script:ProbeDegrees) '0'
                    $first.Options['--switch-degrees'] = $row.live_switch_degrees
                    $source += "; live_switch_degrees: live_switch_s$(if ($switch.Seconds -lt 0) { ' (negative, taken as 0)' }) over the simulator's turn of her through $($script:ProbeDegrees) degrees, $(Format-DoraNumber $turn '0.00') s ('ACE's turn' of fight-sim matchup --turn-degrees $($script:ProbeDegrees); Player.GetRotateDelay), times $($script:ProbeDegrees)"
                }
                else { $source += "; live_switch_degrees: not passed, the simulator gave no turn for --turn-degrees $($script:ProbeDegrees) ('ACE's turn <s> s')" }
            }
            $call = Invoke-DoraSim -Sim $Sim -Base (@('matchup', '--pack', $row.pack) + $packArgs) -Options $first.Options
            $packArgs = @($call.Args | Select-Object -Skip 3)
            $refused = Get-DoraRefusedWords $call.Refused
            $read = Read-FightSimPack $call.Text $count
            $row.sim_clear_s = $read.FightS; $row.sim_death_pct = $read.Death
            $source += "; fight-sim matchup --pack $($row.pack) $($packArgs -join ' '), WITH HER HEALS row $count at once (dies, s to clear)"
            if ($read.Why) { $source += ": $($read.Why)" }
            $source += "$refused; $(Get-DoraSimGivenWords "$($packArgs -join ' ')$refused" -Pack)"
            $source += "; $(Get-DoraInHandWords $inHand "its $($all.Count) engagements' starts (her first cast, its opening when not timed)")"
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

Export-ModuleMember -Function Get-DoraMeasureHeaders, Get-DoraStratified, Get-DoraCreatureGuids, Read-FightSimElements, Get-DoraLineChanges, Get-DoraInHand, Read-DoraGameLog, Read-DoraOrderLines, Get-DoraKindOf, Read-DoraRun, Get-DoraGroundRow, Get-DoraKills, Get-DoraHitsOnHer, Read-FightSimMatchup, Read-FightSimPack, Read-FightSimHealed, Get-DoraHealedKill, Resolve-DoraKind, Get-DoraCrowdKills, Get-DoraKindRows, Get-DoraEngagements, Get-DoraPackRows, Get-DoraRetreatRows, Get-DoraTripLines, ConvertTo-DoraCsvLine, Add-DoraCsvRows

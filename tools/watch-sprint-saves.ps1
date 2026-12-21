# Read-only fallback for a sprint already running without server capture. Never
# label a shard save with the level of the client that requested it.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Sprint,
    [Parameter(Mandatory)][long]$Boot,
    [Parameter(Mandatory)][ValidatePattern('^0x[0-9A-Fa-f]{8}$')][string]$Guid,
    [string]$Desk = 'cache/avatar/fresh',
    [switch]$Once
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repo = Split-Path -Parent $PSScriptRoot
Set-Location $repo
$sim = Join-Path $repo 'cache/fight-sim/bin/Lifestone.FightSim.dll'
if (!(Test-Path $sim)) { throw 'Build FightSim first with tools/fight-sim.ps1 help.' }
$id = [Convert]::ToUInt32($Guid,16)
$root = Join-Path (Resolve-Path $Sprint).Path ('history/{0:X8}' -f $id)
[void][IO.Directory]::CreateDirectory($root)
$log = Join-Path $root 'captures.ndjson'
function Read-Status { Get-Content -LiteralPath (Join-Path $Desk 'status.json') -Raw | ConvertFrom-Json }
function Write-Capture($entry) {
    $entry.utc = [DateTime]::UtcNow.ToString('o')
    $entry.boot = $Boot
    $entry.guid = $Guid
    [IO.File]::AppendAllText($log, (($entry | ConvertTo-Json -Compress) + "`n"))
}
$deadline = [DateTime]::UtcNow.AddDays(7)
$next = [DateTime]::MinValue
$stage = Join-Path $root ("partial-$PID.json")
$lastSeen = 0
$lastWorld = $null
$finished = $null
do {
    try {
        $s = Read-Status
        if ($s.boot -ne $Boot) { break }
        if ($s.session.phase -eq 'InWorld' -and $s.level -gt 0 -and
            [DateTimeOffset]::UtcNow - [DateTimeOffset]$s.at_utc -lt [TimeSpan]::FromMinutes(5)) {
            if ($s.character.guid -ne $Guid) { break }
            $lastWorld = $s
            $finished = $null
        } else {
            # The final level may first reach the shard at logoff.
            if (!$lastWorld) { break }
            if (!$finished) { $finished = [DateTime]::UtcNow.AddMinutes(5) }
            if ([DateTime]::UtcNow -gt $finished) { break }
            $s = $lastWorld
        }
        $level = [int]$s.level
        $dir = Join-Path $root ("level-{0:D3}" -f $level)
        if ($level -ne $lastSeen) {
            [void][IO.Directory]::CreateDirectory($dir)
            $client = Join-Path $dir 'client.json'
            if (!(Test-Path $client)) {
                $sections = @{}
                foreach ($key in 'attributes','skills','spells','buffs','inventory','equipped','gear','armour','quests','house','spellbar') {
                    $file = Join-Path $Desk "sheets/$key.json"
                    if (Test-Path $file) {
                        $row = Get-Content $file -Raw | ConvertFrom-Json -AsHashtable
                        if ([DateTimeOffset]$row.at_utc -ge [DateTimeOffset]::FromUnixTimeMilliseconds($Boot)) { $sections[$key] = $row }
                    }
                }
                @{status=$s; sections=$sections; source='asynchronous desk copies, see individual timestamps'} |
                    ConvertTo-Json -Depth 64 -Compress | Set-Content "$client.tmp"
                [IO.File]::Move("$client.tmp",$client)
            }
            Write-Capture @{ event='observed'; level=$level; xp=$s.xp.total; at=$s.at_utc }
            $lastSeen = $level
            $next = [DateTime]::MinValue
        }
        if (!(Test-Path "$dir/sheet.json") -and [DateTime]::UtcNow -ge $next) {
            $next = [DateTime]::UtcNow.AddSeconds(45)
            $name = $s.character.name
            $result = & dotnet $sim sheet --her $name --sheet-file $stage 2>&1
            if ($LASTEXITCODE -ne 0) { throw "FightSim export failed ($LASTEXITCODE)" }
            $sheet = Get-Content -Raw -LiteralPath $stage | ConvertFrom-Json -AsHashtable
            if ($sheet.save.character_id -ne $id -or $sheet.character -ne $name) { throw 'Different saved character' }
            $xp = ($sheet.save.tables.biota_properties_int64 | Where-Object { $_.object_Id -eq $id -and $_.type -eq 1 }).value
            if ($sheet.level -eq $level) {
                $s | ConvertTo-Json -Depth 32 | Set-Content "$dir/observed.json"
                [IO.File]::Move($stage,"$dir/sheet.json")
                Write-Capture @{ event='saved'; level=$level; saved_xp=$xp; observed_xp=$s.xp.total; source='shard' }
            } else {
                Write-Capture @{ event='retry'; level=$level; shard_level=$sheet.level; saved_xp=$xp }
            }
        }
    } catch {
        Write-Capture @{ event='error'; reason=$_.Exception.GetType().Name; level=$lastSeen }
    } finally {
        if (Test-Path $stage) { [IO.File]::Delete($stage) }
    }
    if (!$Once) { Start-Sleep -Seconds 3 }
} while (!$Once -and [DateTime]::UtcNow -lt $deadline)

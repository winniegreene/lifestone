<#
.SYNOPSIS
    Resets Koji the Enchanter for a re-created climber: drops every piece the climber banked with him, then tops up his kit.

.DESCRIPTION
    The owner's rule (CLAUDE.md, "Accounts"): when a climber is re-created, Koji is reset with her. Two steps, each check, act, check:

    1. While Koji runs (his desk is online), every banked piece whose giver has the -Giver name, under any object id, is dropped
       through his desk, one order at a time (docs/bot-orders.md: `drop` with `force`, since a banked piece is refused without it).
       Each piece is read again from his live inventory before its order, and its report must say done:dropped and that the notebook
       struck it before the next goes. Any other outcome stops the tool by name.
    2. With -Kit, once Koji is stopped (his desk closed), his kit is run again (`--scenario=bot-create --account=buffbot`,
       docs/session.md section 171). The kit's item step tops his Prismatic Tapers back to a full stack (BotKit, BuffBotWire.RestockTo).
       The kit refuses to start while his desk is online, because the account can hold one login.

    The tool starts and stops nothing else: stopping Koji and starting him again is the lead's (CLAUDE.md, "Live runs").

.PARAMETER Giver
    The climber's name as Koji's notebook holds it (default Qwinnie). Case-blind.

.PARAMETER Kit
    Run step 2 instead of step 1: Koji's kit, which needs his desk closed.

.PARAMETER Plan
    Prints what would be dropped (or the kit's command) and does nothing.

.PARAMETER WaitSeconds
    How long each drop's report may take (default 360): an order waits until he has no cast, round or bank give in hand.

.EXAMPLE
    pwsh -File tools\koji-reset.ps1 -Plan
.EXAMPLE
    pwsh -File tools\koji-reset.ps1
.EXAMPLE
    pwsh -File tools\koji-reset.ps1 -Kit
#>
[CmdletBinding()]
param(
    [ValidatePattern('^[A-Za-z][A-Za-z ''-]{0,31}$')] [string] $Giver = 'Qwinnie',
    [switch] $Kit,
    [switch] $Plan,
    [ValidateRange(30, 1800)] [int] $WaitSeconds = 360
)
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$desk = Join-Path $repoRoot 'server\runtime\buffbot\desk'

function Stop-Reset([string] $why) { Write-Host "[koji-reset] REFUSED: $why"; exit 1 }
function Read-DeskJson([string] $name) { Get-Content -LiteralPath (Join-Path $desk $name) -Raw | ConvertFrom-Json }

function Test-DeskOnline {
    if (-not (Test-Path -LiteralPath (Join-Path $desk 'status.json'))) { return $false }
    $status = Read-DeskJson 'status.json'
    # ConvertFrom-Json already reads an ISO time with its Z as a UTC DateTime; parsing its local string again would shift it by the zone
    $at = if ($status.at_utc -is [DateTime]) { $status.at_utc } else { [DateTime]::Parse([string]$status.at_utc, [Globalization.CultureInfo]::InvariantCulture, [Globalization.DateTimeStyles]::RoundtripKind) }
    $age = ([DateTime]::UtcNow - $at.ToUniversalTime()).TotalSeconds
    return ($status.desk.open -and $age -lt 20) # 20 s: the MCP's stale line for his picture (docs/bot-orders.md section 4)
}

if ($Kit) {
    $command = 'dotnet run --disable-build-servers --no-build --project src/Lifestone.Headless -- --scenario=bot-create --account=buffbot'
    if ($Plan) { Write-Host "[koji-reset] kit: $command"; exit 0 }
    if (Test-DeskOnline) { Stop-Reset "Koji's desk is online: stop him first (the buffbot account holds one login)" }
    $userDotnet = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet' # the per-user SDK (CLAUDE.md, "Build and test"); this process only
    if (Test-Path -LiteralPath (Join-Path $userDotnet 'dotnet.exe')) { $env:DOTNET_ROOT = $userDotnet; $env:PATH = "$userDotnet;$env:PATH" }
    foreach ($name in 'DOTNET_CLI_TELEMETRY_OPTOUT', 'DOTNET_NOLOGO') { Set-Item "env:$name" '1' }
    $env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'; $env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
    Push-Location $repoRoot
    try {
        (Get-Process -Id $PID).PriorityClass = 'BelowNormal'
        & dotnet run --disable-build-servers --no-build --project src/Lifestone.Headless -- --scenario=bot-create --account=buffbot
        $code = $LASTEXITCODE
    } finally { Pop-Location }
    Write-Host "[koji-reset] kit: exit $code"
    exit $code
}

if (-not (Test-DeskOnline)) { Stop-Reset "Koji's desk is not online (status.json missing, closed or older than 20 s): the drops need him running" }
$status = Read-DeskJson 'status.json'
$koji = $status.character.guid

function Get-GiverPieces {
    @((Read-DeskJson 'inventory.json').items | Where-Object { $_.kind -eq 'banked' -and $_.banked.giver -ieq $Giver })
}

$pieces = Get-GiverPieces
Write-Host "[koji-reset] $($pieces.Count) banked piece(s) of '$Giver' (givers: $((@($pieces | ForEach-Object { $_.banked.giver_guid }) | Sort-Object -Unique) -join ', '))"
if ($Plan) { $pieces | ForEach-Object { Write-Host "  $($_.guid) $($_.name) [$($_.banked.inscription)]" }; exit 0 }

$dropped = 0
while ($true) {
    $piece = Get-GiverPieces | Select-Object -First 1
    if (-not $piece) { break }
    $seq = [long][Math]::Floor([DateTime]::UtcNow.Ticks / 10) # whole microseconds: an inbox name is <digits>-<id>.json, and a double prints as 6.39E+16
    $id = "reset-$seq"
    $order = [ordered]@{
        v = 1; id = $id; kind = 'drop'; by = 'owner'
        why = "the owner's rule: a re-created climber's bank is cleared ($Giver)"
        issued_utc = [DateTime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ss.fffZ'); expires_s = 300; dry_run = $false
        guard = @{ character_guid = $koji }; args = @{ item = $piece.guid; force = $true }
    }
    $tmp = Join-Path $desk "inbox\$seq-$id.json.tmp"
    $order | ConvertTo-Json -Compress -Depth 4 | Set-Content -LiteralPath $tmp -Encoding utf8NoBOM
    Move-Item -LiteralPath $tmp -Destination ($tmp -replace '\.tmp$', '')
    $report = $null
    $deadline = [DateTime]::UtcNow.AddSeconds($WaitSeconds)
    while ([DateTime]::UtcNow -lt $deadline) {
        $path = Join-Path $desk "outbox\$id.json"
        if (Test-Path -LiteralPath $path) {
            try { $report = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json } catch { $report = $null }
            if ($report -and $report.state -ne 'running') { break }
        }
        Start-Sleep -Seconds 1
    }
    $state = if ($report) { "$($report.state):$($report.name)" } else { "no report in $WaitSeconds s" }
    Write-Host "[koji-reset] $($piece.guid) '$($piece.name)' #$($piece.banked.number) -> $state"
    if ($state -ne 'done:dropped' -or -not $report.evidence.struck_from_bank) { Stop-Reset "the drop of $($piece.guid) ended ${state}: $($report | ConvertTo-Json -Compress -Depth 4)" }
    $dropped++
}
Write-Host "[koji-reset] done: $dropped dropped; '$Giver' holds $(@(Get-GiverPieces).Count) banked piece(s) now. Next: stop Koji, run this tool with -Kit, start him again."

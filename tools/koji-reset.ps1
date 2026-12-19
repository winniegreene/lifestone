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
       docs/session.md section 171). The kit's item step tops his Prismatic Tapers back to a full stack (BotKit, BuffBotWire.RestockTo) and
       his trade notes back to their count (BotKit.NoteCount).
       The kit refuses to start while his desk is online, because the account can hold one login.

    The tool starts and stops nothing else: stopping Koji and starting him again is the lead's (CLAUDE.md, "Live runs").

.PARAMETER Giver
    The climber's name as Koji's notebook holds it (default Qwinnie). Case-blind.

.PARAMETER Kit
    Run step 2 instead of step 1: Koji's kit, which needs his desk closed.

.PARAMETER Plan
    Prints what would be dropped (or the kit's command) and does nothing.

.PARAMETER ExpectedBoot
    The desk opening time verified by the sprint. A changed desk refuses the reset.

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
    [string] $ExpectedBoot = '',
    [ValidateRange(30, 1800)] [int] $WaitSeconds = 360
)
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
Import-Module (Join-Path $PSScriptRoot 'lib/Toolchain.psm1') -Force -DisableNameChecking
Import-Module (Join-Path $PSScriptRoot 'lib/BuildStamp.psm1') -Force -DisableNameChecking
$runtime = Join-Path (Get-LifestoneServerRoot -RepoRoot $repoRoot) 'runtime'
$desk = Join-Path $runtime 'buffbot/desk'

function Stop-Reset([string] $why) { Write-Host "[koji-reset] REFUSED: $why"; exit 1 }
Import-Module (Join-Path $PSScriptRoot 'lib/KojiDesk.psm1') -Force -DisableNameChecking
function Test-DeskOnline { Test-KojiDeskOnline -Desk $desk }

if ($Kit) {
    $assembly = Get-LifestoneHeadlessAssembly -RepoRoot $repoRoot
    if ($Plan) { Write-Host "[koji-reset] kit: dotnet $assembly --scenario=bot-create --account=buffbot"; exit 0 }
    if (Test-DeskOnline) { Stop-Reset "Koji's desk is online: stop him first (the buffbot account holds one login)" }
    $stamp = Test-LifestoneBuildStamp -RepoRoot $repoRoot -Target headless
    if (!$stamp.Ok) { Stop-Reset $stamp.Refusal }
    $env:LIFESTONE_SERVER_RUNTIME = $runtime
    $env:DOTNET_ROOT = Find-LifestoneDotnetRoot
    $env:PATH = "$env:DOTNET_ROOT$([IO.Path]::PathSeparator)$env:PATH"
    foreach ($name in 'DOTNET_CLI_TELEMETRY_OPTOUT', 'DOTNET_NOLOGO') { Set-Item "env:$name" '1' }
    $env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'; $env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
    Push-Location $repoRoot
    try {
        (Get-Process -Id $PID).PriorityClass = 'BelowNormal'
        & (Join-Path $env:DOTNET_ROOT (Get-LifestoneExe)) $assembly --scenario=bot-create --account=buffbot
        $code = $LASTEXITCODE
    } finally { Pop-Location }
    Write-Host "[koji-reset] kit: exit $code"
    exit $code
}

if (-not (Test-DeskOnline)) { Stop-Reset "Koji's desk is not online (status.json missing, closed or older than 20 s): the drops need him running" }
$boot = $null
function Get-ResetSnapshot {
    # An inventory change can land between the two file reads. Wait for the matching status.
    $deadline = [DateTime]::UtcNow.AddSeconds(5)
    do {
        $picture = Get-KojiSnapshot -Desk $desk -Giver $Giver
        if ($picture) { break }
        Start-Sleep -Milliseconds 250
    } while ([DateTime]::UtcNow -lt $deadline)
    if (!$picture) { Stop-Reset "Koji's status and inventory must be online and consistent" }
    if ($boot -and ($picture.Status.boot_utc -ne $boot -or $picture.Status.character.guid -ne $koji)) {
        Stop-Reset 'Koji changed during the reset'
    }
    return $picture
}

$before = Get-ResetSnapshot
$boot = $before.Status.boot_utc
if ($ExpectedBoot -and ([datetime]$boot).ToUniversalTime().ToString('o') -ne $ExpectedBoot) {
    Stop-Reset 'The desk changed since the sprint checked the Koji process.'
}
$koji = $before.Status.character.guid
$pieces = $before.Pieces
Write-Host "[koji-reset] $($pieces.Count) banked piece(s) of '$Giver' (givers: $((@($pieces | ForEach-Object { $_.banked.giver_guid }) | Sort-Object -Unique) -join ', '))"
if ($Plan) { $pieces | ForEach-Object { Write-Host "  $($_.guid) $($_.name) [$($_.banked.inscription)]" }; exit 0 }

$dropped = 0
while ($true) {
    $piece = (Get-ResetSnapshot).Pieces | Select-Object -First 1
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
    # The report may arrive before the desk publishes the updated inventory. Never queue the same drop twice.
    $until = [DateTime]::UtcNow.AddSeconds(20)
    while ($piece.guid -in (Get-ResetSnapshot).Pieces.guid) {
        if ([DateTime]::UtcNow -ge $until) { Stop-Reset "the dropped item $($piece.guid) is still listed" }
        Start-Sleep -Milliseconds 250
    }
    $dropped++
}
if ((Get-ResetSnapshot).Pieces.Count) { Stop-Reset "Bank still contains pieces for $Giver" }
Write-Host "[koji-reset] done: $dropped dropped; '$Giver' holds 0 banked pieces now."

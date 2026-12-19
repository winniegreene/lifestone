<#
    Koji the Enchanter's desk files (server/runtime/buffbot/desk): the one reader of whether his desk is online, for
    tools/koji-reset.ps1 and tools/sprint.ps1.
#>
Set-StrictMode -Version Latest

function Read-KojiDeskJson {
    param([Parameter(Mandatory)] [string] $Desk, [Parameter(Mandatory)] [string] $Name)
    Get-Content -LiteralPath (Join-Path $Desk $Name) -Raw | ConvertFrom-Json
}

function Test-KojiDeskOnline {
    <# True when status.json says the desk is open and was written under 20 s ago (docs/bot-orders.md section 4: the MCP's stale line for his picture). #>
    param([Parameter(Mandatory)] [string] $Desk, $Status)
    if (-not (Test-Path -LiteralPath (Join-Path $Desk 'status.json'))) { return $false }
    if (!$Status) { $Status = Read-KojiDeskJson -Desk $Desk -Name 'status.json' }
    # ConvertFrom-Json already reads an ISO time with its Z as a UTC DateTime; parsing its local string again would shift it by the zone
    $at = if ($status.at_utc -is [DateTime]) { $status.at_utc } else { [DateTime]::Parse([string]$status.at_utc, [Globalization.CultureInfo]::InvariantCulture, [Globalization.DateTimeStyles]::RoundtripKind) }
    $age = ([DateTime]::UtcNow - $at.ToUniversalTime()).TotalSeconds
    return ($status.desk.open -and $age -ge 0 -and $age -lt 20)
}

function Get-KojiSnapshot {
    # The desk replaces inventory before status. Never act on a mixture of two pictures.
    param([Parameter(Mandatory)] [string] $Desk, [string] $Giver = 'Qwinnie')
    if (!(Test-Path -LiteralPath (Join-Path $Desk 'status.json'))) { return }
    $status = Read-KojiDeskJson $Desk 'status.json'
    if (!(Test-KojiDeskOnline $Desk $status)) { return }
    $inventory = Read-KojiDeskJson $Desk 'inventory.json'
    if ($status.character.name -ne 'Koji the Enchanter' -or $status.character.guid -ne $inventory.character.guid -or
        $status.pack.inventory_version -ne $inventory.version -or $inventory.at_utc -lt $status.boot_utc) {
        return
    }
    $pieces = @($inventory.items | Where-Object { $_.kind -eq 'banked' -and $_.banked.giver -ieq $Giver })
    $held = @($status.bank.by_giver | Where-Object { $_.name -ieq $Giver } | ForEach-Object { $_.held } | ForEach-Object { $_.item })
    if ($held.Count -ne $pieces.Count -or @($pieces | Where-Object { $_.guid -notin $held }).Count) {
        throw "Koji's bank and inventory disagree for $Giver. No further action."
    }
    [pscustomobject]@{
        Status = $status
        Pieces = $pieces
        Idle = $status.phase -eq 'Idle' -and !$status.round -and !$status.desk.in_hand -and !$status.desk.waiting
    }
}

function Test-KojiSprintReady {
    param([Parameter(Mandatory)] $Snapshot, [Parameter(Mandatory)] [int] $ProcessId)
    $s = $Snapshot.Status
    $ledger = $s.ledger
    return ($ProcessId -gt 0 -and $s.process_id -eq $ProcessId -and $Snapshot.Idle -and $Snapshot.Pieces.Count -eq 0 -and
        $ledger.tapers_restock_to -gt 0 -and $ledger.opening_tapers -ge $ledger.tapers_restock_to -and
        $ledger.kit_notes_target -gt 0 -and $ledger.kit_notes -ge $ledger.kit_notes_target)
}

Export-ModuleMember -Function Read-KojiDeskJson, Test-KojiDeskOnline, Get-KojiSnapshot, Test-KojiSprintReady

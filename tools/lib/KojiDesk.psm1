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
    param([Parameter(Mandatory)] [string] $Desk)
    if (-not (Test-Path -LiteralPath (Join-Path $Desk 'status.json'))) { return $false }
    $status = Read-KojiDeskJson -Desk $Desk -Name 'status.json'
    # ConvertFrom-Json already reads an ISO time with its Z as a UTC DateTime; parsing its local string again would shift it by the zone
    $at = if ($status.at_utc -is [DateTime]) { $status.at_utc } else { [DateTime]::Parse([string]$status.at_utc, [Globalization.CultureInfo]::InvariantCulture, [Globalization.DateTimeStyles]::RoundtripKind) }
    $age = ([DateTime]::UtcNow - $at.ToUniversalTime()).TotalSeconds
    return ($status.desk.open -and $age -lt 20)
}

Export-ModuleMember -Function Read-KojiDeskJson, Test-KojiDeskOnline

# Only the fresh sprint calls this module. A resume never clears the bank.
Set-StrictMode -Version Latest
Import-Module (Join-Path $PSScriptRoot 'KojiDesk.psm1') -DisableNameChecking
Import-Module (Join-Path $PSScriptRoot 'Toolchain.psm1') -DisableNameChecking
Import-Module (Join-Path $PSScriptRoot 'BuildStamp.psm1') -DisableNameChecking

function Get-KojiHostRoot {
    # Match the actual headless process, never a dotnet run wrapper or an arbitrary PID file.
    param([string] $CommandLine)
    if ($CommandLine -match '^\s*"?(?:.*[\\/])?dotnet(?:\.exe)?"?\s+(?:exec\s+)?"?(?<root>.+?)[\\/]src[\\/]Lifestone\.Headless[\\/]bin[\\/](?:Debug|Release)[\\/]net[\d.]+[\\/]Lifestone\.Headless\.dll"?\s+--scenario=bot-run\s+--account=buffbot\s*$') {
        if ([IO.Path]::IsPathFullyQualified($Matches.root)) { return $Matches.root }
    }
}

function Find-SprintKojiProcess {
    param([Parameter(Mandatory)] [string] $Desk)
    # Existing bots may predate process_id. Require a unique host attached to the same runtime.
    $hosts = @(foreach ($proc in @(Get-Process -Name dotnet -ErrorAction SilentlyContinue)) {
        if ($IsWindows) {
            $line = (Get-CimInstance Win32_Process -Filter "ProcessId=$($proc.Id)" | Select-Object -ExpandProperty CommandLine)
        } else {
            $line = & /bin/ps -ww -p $proc.Id -o command= 2>$null
        }
        if (!$line) { continue }
        $root = Get-KojiHostRoot $line
        if (!$root) { continue }
        $runtime = Find-LifestoneServerRuntime -RepoRoot $root -AllowMissing
        if ($runtime -and (Join-Path $runtime 'buffbot/desk') -eq $Desk) { $proc }
    })
    if ($hosts.Count -gt 1) { throw 'Multiple Koji clients found on the main backend. Cannot safely reset.' }
    if ($hosts.Count) { return $hosts[0] }
}

function Wait-SprintKoji {
    param([string] $Desk, [Diagnostics.Process] $Process, [switch] $New, [switch] $Ready)
    $deadline = [DateTime]::UtcNow.AddSeconds(240)
    do {
        if ($Process.HasExited) { throw "Koji exited before the sprint (pid $($Process.Id)). Check his log." }
        $pic = Get-KojiSnapshot -Desk $Desk
        if ($pic) {
            $s = $pic.Status
            if (($New -or $s.PSObject.Properties['process_id']) -and $s.process_id -ne $Process.Id) {
                throw 'Koji desk belongs to a different process.'
            }
            if ([datetime]$s.boot_utc -lt $Process.StartTime.ToUniversalTime().AddSeconds(-1)) {
                throw 'Koji desk predates the running client.'
            }
            if ($Ready -and $pic.Pieces.Count) { throw 'Qwinnie still has banked items after the reset.' }
            if ($Ready) {
                if (Test-KojiSprintReady $pic $Process.Id) { return $pic }
            } elseif ($pic.Idle) { return $pic }
        }
        Start-Sleep -Seconds 1
    } while ([DateTime]::UtcNow -lt $deadline)
    throw "Koji did not become ready within 240 seconds. Check his desk, inventory, tapers and trade notes. Qwinnie was not started."
}

function Reset-SprintKojiBank {
    param([string] $Desk, [Diagnostics.Process] $Process)
    $before = Wait-SprintKoji $Desk $Process
    $boot = ([datetime]$before.Status.boot_utc).ToUniversalTime().ToString('o')
    & (Get-Process -Id $PID).Path -NoProfile -File (Join-Path $PSScriptRoot '../koji-reset.ps1') -Giver Qwinnie -ExpectedBoot $boot | Out-Host
    if ($LASTEXITCODE) { throw 'Koji bank reset failed.' }
    $after = Wait-SprintKoji $Desk $Process
    if ($before.Status.boot_utc -ne $after.Status.boot_utc -or $after.Pieces.Count) { throw 'Koji changed or the bank is not empty.' }
    $current = Find-SprintKojiProcess $Desk
    if (!$current -or $current.Id -ne $Process.Id -or $current.StartTime -ne $Process.StartTime -or $Process.HasExited) {
        throw 'Koji process changed during reset.'
    }
    if ($IsWindows) { Stop-Process -InputObject $Process -ErrorAction Stop }
    else {
        # The headless client handles Ctrl+C by cancelling its runner and closing the desk.
        & /bin/kill -INT $Process.Id
        if ($LASTEXITCODE) { throw 'Could not signal Koji.' }
    }
    if (!$Process.WaitForExit(60000)) { throw 'Koji did not exit within 60 seconds. Kit skipped.' }
    $until = [DateTime]::UtcNow.AddSeconds(25)
    while (Test-KojiDeskOnline $Desk) {
        if ([DateTime]::UtcNow -gt $until) { throw 'Koji desk stayed online after shutdown.' }
        Start-Sleep -Seconds 1
    }
}

function Start-SprintKoji {
    param([string] $RepoRoot, [string] $OutDir, [string] $Name)
    & (Get-Process -Id $PID).Path -NoProfile -File (Join-Path $PSScriptRoot '../koji-reset.ps1') -Kit | Out-Host
    if ($LASTEXITCODE) { throw 'Koji kit failed.' }
    $assembly = Get-LifestoneHeadlessAssembly $RepoRoot
    $log = Join-Path $OutDir "$Name.log"
    $launch = @{
        FilePath = Join-Path (Find-LifestoneDotnetRoot) (Get-LifestoneExe)
        ArgumentList = @(('"' + $assembly + '"'), '--scenario=bot-run', '--account=buffbot')
        WorkingDirectory = $RepoRoot
        RedirectStandardOutput = $log
        RedirectStandardError = "$log.err"
        PassThru = $true
    }
    if ($IsWindows) { $launch.WindowStyle = 'Hidden' }
    $proc = Start-Process @launch
    Set-Content -LiteralPath (Join-Path $OutDir 'koji.pid') -Value "$($proc.Id)" -Encoding utf8
    Write-Host "[sprint] Koji started (pid $($proc.Id), log $log)"
    return $proc
}

function Invoke-SprintKoji {
    param([Parameter(Mandatory)] [string] $RepoRoot, [Parameter(Mandatory)] [string] $Desk, [Parameter(Mandatory)] [string] $OutDir)
    $old = Find-SprintKojiProcess $Desk
    if (!$old -and (Test-KojiDeskOnline $Desk)) { throw 'An online Koji could not be identified safely. Bank unchanged.' }
    if (!$old) {
        # A first installation needs bot-create. An existing offline bank is only visible after login.
        $old = Start-SprintKoji $RepoRoot $OutDir 'koji'
        $first = Wait-SprintKoji $Desk $old -New
        if (!$first.Pieces.Count) {
            $null = Wait-SprintKoji $Desk $old -New -Ready
            return $old
        }
    }
    Reset-SprintKojiBank $Desk $old
    $fresh = Start-SprintKoji $RepoRoot $OutDir 'koji-fresh'
    $null = Wait-SprintKoji $Desk $fresh -New -Ready
    return $fresh
}

Export-ModuleMember -Function Invoke-SprintKoji, Get-KojiHostRoot, Find-SprintKojiProcess

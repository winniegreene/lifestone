<#
    The parts of tools\sprint.ps1 that need no backend and no game: which system this is, the steps of the plan with their
    command lines, and the read-only check of what a machine needs before the steps can run. Tested in
    SprintScriptTests; nothing here starts a process or writes a file.
#>
Set-StrictMode -Version Latest

$script:Climber = 'Qwinnie'
$script:Accounts = @('qwinnie', 'buffbot', 'wren')

function Get-SprintPlatform {
    if ([System.Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([System.Runtime.InteropServices.OSPlatform]::Windows)) { return 'windows' }
    if ([System.Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([System.Runtime.InteropServices.OSPlatform]::OSX)) { return 'macos' }
    return 'linux'
}

function Get-SprintClimbArguments {
    <#
      climb.ps1's arguments for the sprint. No -GameOption and no -HoldGrounds: the climber's settings file decides how she
      plays, copied from tools/templates/Autopilot-Qwinnie.ini at her re-creation (an old file of hers is renamed aside). No -Record: the
      recording is Windows Graphics Capture. -NoDisplayHold off Windows: climb's display hold is a Windows call, and
      the launcher holds the Mac awake with caffeinate instead.
    #>
    param([Parameter(Mandatory)] [string] $Platform, [int] $TargetLevel = 126, [Parameter(Mandatory)] [string] $OutDir)
    $arguments = @('-NoProfile', '-File', 'tools/climb.ps1', '-Climber', $script:Climber, '-OneWindow', '-NoBuild',
        '-TargetLevel', "$TargetLevel", '-Finish', 'wand,villa', '-SteerRun', 'fresh', '-OutDir', $OutDir)
    if ($TargetLevel -ge 80) { $arguments += @('-NoOrders', '-RequireM6') }
    if ($Platform -ne 'windows') { $arguments += '-NoDisplayHold' }
    return , $arguments
}

function Get-SprintBackendAction {
    param([Parameter(Mandatory)] $State)
    if (@($State.Stray).Count) { throw 'Untracked server processes are running. Check the main backend before starting a sprint.' }
    if ($State.Ace -and $State.ModReady -and $State.MariaDb) { return 'reuse' }
    if ($State.Ace -or $State.MariaDb) { throw 'The main backend is only partly ready. Check its status before starting a sprint.' }
    return 'setup'
}

function Get-SprintPlan {
    <# The steps in order: Name, Why (a sentence for a player), Commands (what runs, as it would be typed). #>
    param([Parameter(Mandatory)] [string] $Platform, [int] $TargetLevel = 126, [Parameter(Mandatory)] [string] $OutDir, [string] $ServerRoot = 'server')
    $headless = 'dotnet Lifestone.Headless.dll --scenario={0} --account=buffbot'
    $climb = 'pwsh ' + ((Get-SprintClimbArguments -Platform $Platform -TargetLevel $TargetLevel -OutDir $OutDir) -join ' ')
    $clock = if ($TargetLevel -gt 80) { ' The clock freezes at level 80 and stays visible while she continues.' } else { '' }
    if ($Platform -eq 'macos') { $climb = "caffeinate -dimsu $climb" }
    @(
        [pscustomobject]@{ Name = 'check'; Why = 'The machine has what the sprint needs.'; Commands = @('read-only: PowerShell 7, the .NET SDK, Godot 4.7.2 .NET, your dat files' + $(if ($Platform -ne 'windows') { ', MariaDB' } else { '' })) }
        [pscustomobject]@{ Name = 'server setup'; Why = 'Reuse a ready backend. Install the mod from this checkout when stopped.'; Commands = @("pwsh -NoProfile -File $ServerRoot/setup-server.ps1 -ModSource server/mod") }
        [pscustomobject]@{ Name = 'accounts'; Why = 'Add missing accounts on the same backend.'; Commands = @($script:Accounts | ForEach-Object { "pwsh -NoProfile -File $ServerRoot/setup-server.ps1 -AddAccount $_" }) }
        [pscustomobject]@{ Name = 'build'; Why = 'The game and the headless host are built from this checkout.'; Commands = @('dotnet build Lifestone.slnx --disable-build-servers') }
        [pscustomobject]@{ Name = 'server'; Why = 'Start the server if needed. Verify the save connection before resetting Koji.'; Commands = @("pwsh -NoProfile -File $ServerRoot/start-server.ps1") }
        [pscustomobject]@{ Name = 'koji kit'; Why = 'Clear only Qwinnie''s old bank with Koji online, stop the verified bot and replenish his kit.'; Commands = @('pwsh -NoProfile -File tools/koji-reset.ps1 -Giver Qwinnie', ('pwsh -NoProfile -File tools/koji-reset.ps1 -Kit (' + ($headless -f 'bot-create') + ')')) }
        [pscustomobject]@{ Name = 'koji run'; Why = 'Start this build and verify its process, empty Qwinnie bank, tapers and notes before creation.'; Commands = @(($headless -f 'bot-run') + ' (in the background; its log and pid are in the output folder)') }
        [pscustomobject]@{ Name = 'climb'; Why = "Wren starts headless. A fresh Qwinnie swears to her and climbs to level $TargetLevel on her own.$clock"; Commands = @($climb) }
    )
}

function Assert-SprintDailyGround {
    param([string] $Ready, [string] $Key, [string] $WalkCode)
    $folder = Join-Path $Ready $Key
    foreach ($name in "$Key.json", "$Key.proof.json", "$Key.travel.json") {
        if (-not (Test-Path -LiteralPath (Join-Path $folder $name) -PathType Leaf)) { throw "Missing daily map file $name in $folder" }
    }
    $proof = Get-Content -LiteralPath (Join-Path $folder "$Key.proof.json") -Raw | ConvertFrom-Json
    if (!$WalkCode -or $proof.walk_code -ne $WalkCode -or @($proof.refusals | Where-Object { $_ }).Count) {
        throw "Daily map $Key needs a successful walk on this build. Check grounds-ready before resetting."
    }
}

function Get-SprintPreflight {
    <# Read-only. One object per need: Name, Ok, Detail, Fix. Warns (Ok true, Fix set) for what is only recommended. #>
    param([Parameter(Mandatory)] [string] $RepoRoot, [Parameter(Mandatory)] [string] $Platform)
    $toolchain = Join-Path $PSScriptRoot 'Toolchain.psm1'
    # Do not unload the caller's Toolchain commands during preflight.
    Import-Module $toolchain -DisableNameChecking
    $results = [Collections.Generic.List[object]]::new()
    # A fix is kept only for what is missing or recommended, so a line that is fine carries no advice.
    $add = { param($n, $ok, $d, $f, $advise = $false) $results.Add([pscustomobject]@{ Name = $n; Ok = $ok; Detail = $d; Fix = $(if ($ok -and -not $advise) { '' } else { $f }) }) }

    $major = $PSVersionTable.PSVersion.Major
    & $add 'PowerShell 7' ($major -ge 7) "version $($PSVersionTable.PSVersion)" 'Install PowerShell 7 (https://learn.microsoft.com/powershell/scripting/install/installing-powershell).'

    try { $root = Find-LifestoneDotnetRoot; & $add '.NET 10 SDK' $true $root '' }
    catch { & $add '.NET 10 SDK' $false ($_.Exception.Message.Split("`n")[0]) 'Install the .NET 10 SDK (global.json); a per-user install in ~/.dotnet is found by itself.' }

    try { $godot = Find-LifestoneGodot -RepoRoot $RepoRoot; & $add 'Godot 4.7.2 .NET' $true $godot '' }
    catch {
        $folder = if ($Platform -eq 'macos') { 'Godot_v4.7.2-stable_mono_macos' } else { 'Godot_v4.7.2-stable_mono_*' }
        & $add 'Godot 4.7.2 .NET' $false ($_.Exception.Message.Split("`n")[0]) "Download Godot 4.7.2 (the .NET edition) from the godotengine/godot releases and unzip it into a Tools folder beside this checkout (Tools/$folder), or set LIFESTONE_GODOT to its executable."
    }

    $folders = if ($env:LIFESTONE_DAT_DIR) { $env:LIFESTONE_DAT_DIR } else {
        Get-LifestoneCheckouts -RepoRoot $RepoRoot | ForEach-Object { Join-Path $_ 'client' }
    }
    foreach ($dat in @(@('client_portal.dat', $true), @('client_cell_1.dat', $true), @('client_local_English.dat', $true), @('client_highres.dat', $false))) {
        $found = $folders | Where-Object { Test-Path -LiteralPath (Join-Path $_ $dat[0]) -PathType Leaf } | Select-Object -First 1
        $fix = "Copy $($dat[0]) from your own Asheron's Call folder (the one with acclient.exe) into the client folder of this checkout. Lifestone includes none of the game's files."
        if ($dat[1]) { & $add $dat[0] ([bool]$found) $(if ($found) { Join-Path $found $dat[0] } else { 'not found' }) $fix }
        elseif (-not $found) { & $add "$($dat[0]) (recommended)" $true 'not found: the game runs, with lower-resolution textures' $fix $true }
    }

    if ($Platform -ne 'windows') {
        $serverModule = Join-Path (Get-LifestoneServerRoot -RepoRoot $RepoRoot) 'lib/LifestoneServer.psm1'
        Import-Module ([IO.Path]::GetFullPath($serverModule)) -Force -DisableNameChecking
        $prefix = Get-LsNativeMariaDbPrefix
        & $add 'MariaDB' ([bool]$prefix) $(if ($prefix) { $prefix } else { 'not found' }) 'Install it with: brew install mariadb (or set LIFESTONE_MARIADB_PREFIX to its folder).'
    }
    if ($Platform -eq 'macos') {
        $hasCaffeinate = [bool](Get-Command caffeinate -CommandType Application -ErrorAction SilentlyContinue)
        & $add 'caffeinate' $hasCaffeinate $(if ($hasCaffeinate) { 'found' } else { 'not found' }) 'caffeinate comes with macOS; without it the Mac may sleep during the run.'
    }
    return $results.ToArray()
}

Export-ModuleMember -Function Get-SprintPlatform, Get-SprintClimbArguments, Get-SprintPlan, Get-SprintPreflight, Get-SprintBackendAction, Assert-SprintDailyGround

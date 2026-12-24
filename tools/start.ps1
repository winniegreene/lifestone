#requires -Version 7.0
<#
.SYNOPSIS
    Start Lifestone in Explore or Play, check prerequisites or confirm a fresh M6 sprint.
    -PlanOnly describes the selected mode with no checks, downloads or launches.
#>
[CmdletBinding()]
param(
    [ValidateSet('Explore', 'Play', 'Sprint', 'Check', 'Gear')]
    [string]$Mode,
    [string]$DatDir,
    [switch]$PlanOnly
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repo = Split-Path -Parent $PSScriptRoot
$cache = Join-Path $repo 'cache/launcher'
$remembered = Join-Path $cache 'game-folder.txt'
$pwsh = (Get-Process -Id $PID).Path
Import-Module "$PSScriptRoot/lib/Toolchain.psm1" -DisableNameChecking
Import-Module "$PSScriptRoot/lib/FirstRun.psm1" -DisableNameChecking
Import-Module "$PSScriptRoot/lib/Sprint.psm1" -DisableNameChecking

function Find-LauncherTool($Name, $Package) {
    $override = if ($Name -eq 'SDK') { $env:LIFESTONE_DOTNET_ROOT } else { $env:LIFESTONE_GODOT }
    if (!$override) {
        $local = Find-StartExecutable $Package (Get-StartFolder $Package $cache)
        if ($local) { return $local }
    }
    try {
        if ($Name -eq 'SDK') {
            $exe = Join-Path (Find-LifestoneDotnetRoot) (Get-LifestoneExe)
            # global.json selects the compatible feature band from the repository root.
            $version = & $exe --version 2>$null | Select-Object -Last 1
            if (!$LASTEXITCODE -and $version -match '^10\.0\.\d+$') { return $exe }
        } else {
            $exe = Find-LifestoneGodot -RepoRoot $repo
            $version = if ($IsWindows) { (Get-Item -LiteralPath $exe).VersionInfo.ProductVersion }
                       else { & $exe --version --headless 2>$null | Select-Object -First 1 }
            if ($version -like '4.7.2.*mono*') { return $exe }
        }
    } catch {
        if ($override) { throw }
    }
    if ($override) { throw "Incompatible $Name at $override. Correct or unset its LIFESTONE override." }
}

function Invoke-LauncherStep([string]$Script, [string[]]$Options = @()) {
    & $pwsh -NoProfile -File $Script @Options
    if ($LASTEXITCODE) { throw "$(Split-Path -Leaf $Script) stopped. See the message above." }
}

try {
    # Resolve a command-line folder relative to the caller, including paths with spaces.
    if (!$DatDir) { $DatDir = $env:LIFESTONE_DAT_DIR }
    if ($DatDir) { $DatDir = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($DatDir) }
    Set-Location -LiteralPath $repo
    Write-Host 'Lifestone  |  M6   The level ladder' -ForegroundColor Cyan
    if (!$Mode) {
        Write-Host '  1   Explore Dereth from Holtburg (no server)'
        Write-Host '  2   Play on your private server'
        Write-Host '  3   Check this computer (no installs or game)'
        Write-Host '  4   Fresh sprint (resets characters, confirmation required)'
        Write-Host '  5   Serve Gear, Stats and Wren locally (open in a second terminal)'
        $Mode = switch (Read-Host 'Choose 1-5 or press Enter to quit') {
            '1' { 'Explore' }
            '2' { 'Play' }
            '3' { 'Check' }
            '4' { 'Sprint' }
            '5' { 'Gear' }
            default { exit 0 }
        }
    }
    $platform = Get-SprintPlatform
    $arch = [Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString().ToLowerInvariant()
    $packages = Get-StartPackages $platform $arch
    $required = @(Get-StartDataFiles $Mode)
    if ($Mode -eq 'Gear') {
        $packages.Remove('Godot')
        Write-Host 'Serve the local dashboard at http://127.0.0.1:8787/ (Ctrl+C to stop).'
    } else {
        Write-Host "$Mode on $platform ($arch) needs $($required -join ', ')."
    }
    if ($Mode -eq 'Sprint') {
        Write-Host 'FRESH START. Recreates Qwinnie and Wren, resets Koji and clears the previous villa contents.' -ForegroundColor Yellow
        Write-Host 'Time to 80, then continue to 126. Use only in a dedicated world. This cannot resume a run.'
    }
    if ($PlanOnly) {
        foreach ($package in $packages.Values) { Write-Host $package.url }
        Write-Host 'Plan only. No changes made.'
        exit 0
    }
    if ($Mode -eq 'Sprint' -and (Read-Host 'Type FRESH to confirm, or press Enter to cancel') -cne 'FRESH') {
        Write-Host 'Cancelled. No changes made.'
        exit 0
    }

    $folders = @(
        if ($DatDir) { $DatDir }
        else {
            if (Test-Path -LiteralPath $remembered) { Get-Content -LiteralPath $remembered -TotalCount 1 }
            Get-LifestoneCheckouts $repo | ForEach-Object { Join-Path $_ 'client' }
        }
    )
    $data = if ($required.Count) { Find-StartData $folders $Mode }
    $saveFolder = $data -and $PSBoundParameters.ContainsKey('DatDir')
    if ($required.Count -and !$data -and $Mode -ne 'Check' -and !$DatDir) {
        Write-Host "Paste the path to your Asheron's Call folder. Only its location is remembered."
        $chosen = (Read-Host 'Game folder (Enter to cancel)').Trim().Trim('"').Trim("'")
        if (!$chosen) { exit 0 }
        $data = Find-StartData @($chosen) $Mode
        $saveFolder = $true
    }

    $issues = @(
        if ($required.Count -and !$data) { "Provide one folder with $($required -join ', ') using -DatDir or put them in client/." }
        if ($Mode -ne 'Explore') {
            if (!(Get-Command git -CommandType Application -ErrorAction SilentlyContinue)) {
                if ($IsWindows) { 'Install Git with winget install --id Git.Git --source winget' }
                else { 'Install Git with brew install git' }
            }
        }
        if ($Mode -in 'Play','Sprint','Check') {
            $serverRoot = Get-LifestoneServerRoot -RepoRoot $repo
            Import-Module "$serverRoot/lib/LifestoneServer.psm1" -DisableNameChecking
            if ($IsMacOS -and !(Get-LsNativeMariaDbPrefix)) { 'Install MariaDB with brew install mariadb' }
        }
    )
    if ($data) { Write-Host "Game files found in $data" }
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    $env:DOTNET_NOLOGO = '1'
    $tools = @{}
    $missing = @(
        foreach ($name in $packages.Keys) {
            $tools[$name] = Find-LauncherTool $name $packages[$name]
            if (!$tools[$name]) { $name }
            else { Write-Host "$name found at $($tools[$name])" }
        }
    )
    foreach ($issue in $issues) { Write-Host $issue -ForegroundColor Yellow }
    foreach ($name in $missing) { Write-Host "Available for local install on launch - $($packages[$name].url)" }
    if ($Mode -eq 'Check') {
        if ($issues.Count -or $missing.Count) { exit 1 }
        Write-Host 'Prerequisites found. No game or server started.'
        exit 0
    }
    if ($issues.Count) { exit 1 }
    if ($saveFolder) {
        [IO.Directory]::CreateDirectory($cache) | Out-Null
        [IO.File]::WriteAllText($remembered, $data)
    }
    if ($data) { $env:LIFESTONE_DAT_DIR = $data }
    if ($missing.Count) {
        if ((Read-Host "Download and verify $($missing -join ' and ') in cache/launcher? [y/N]") -notin 'y','yes') { exit 0 }
        foreach ($name in $missing) { $tools[$name] = Install-StartPackage $packages[$name] $cache }
    }
    $env:LIFESTONE_DOTNET_ROOT = $env:DOTNET_ROOT = Split-Path -Parent $tools.SDK
    $env:PATH = "$env:DOTNET_ROOT$([IO.Path]::PathSeparator)$env:PATH"
    if ($tools.ContainsKey('Godot')) { $env:LIFESTONE_GODOT = $tools.Godot }

    switch ($Mode) {
        Explore { Invoke-LauncherStep 'tools/godot.ps1' @('-Run') }
        Gear { Invoke-LauncherStep 'tools/gear-page.ps1' }
        Play {
            $state = Get-LsBackendState (Get-LsConfig)
            if ((Get-SprintBackendAction $state) -eq 'setup') {
                Write-Host 'Preparing the local server. The first build downloads ACE and the world database.'
                Invoke-LauncherStep "$serverRoot/setup-server.ps1" @('-ModSource', "$repo/server/mod")
            }
            Invoke-LauncherStep 'tools/play.ps1'
        }
        Sprint { Invoke-LauncherStep 'tools/sprint.ps1' @('-Go') }
    }
} catch {
    Write-Host $_.Exception.Message -ForegroundColor Red
    exit 1
}

<#
.SYNOPSIS
    The loot table: ACE's own loot generator, run offline over a creature's corpses. Every number it prints is the server's (docs/loot-table.md).

.DESCRIPTION
    Builds tools\loot-table when its sources are newer than the built tool, then runs it with the arguments given. The
    build goes to cache\loot-table\bin of this checkout (gitignored); the tool links the pinned ACE build under
    server\runtime\ace of the main checkout, so it runs from any worktree.

    It reads the local world and shard databases (queries only) and the retail dats, opens no socket and writes nothing
    but files under cache\loot-table\. It runs beside the live server. Any agent may run it: it is not a server script
    and starts no backend (CLAUDE.md, "Numbers come from the corpus").

      pwsh -File tools\loot-table.ps1 ground tusker-barracks          a ground's corpses, priced at its vendors
      pwsh -File tools\loot-table.ps1 creature 1629 --sell-at tusker-barracks
      pwsh -File tools\loot-table.ps1 rank --level 74                 every ladder ground of her band, and a summary
      pwsh -File tools\loot-table.ps1 help                            every command and option

.PARAMETER DotnetRoot
    The .NET SDK root; found as tools\lib\Toolchain.psm1 finds it when omitted.

.PARAMETER Rebuild
    Build even when the built tool is newer than its sources.
#>
[CmdletBinding(PositionalBinding = $false)]
param(
    [string]$DotnetRoot,
    [switch]$Rebuild,
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$Arguments
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

Import-Module (Join-Path $PSScriptRoot 'lib\Toolchain.psm1') -Force
$DotnetRoot = Find-LifestoneDotnetRoot -DotnetRoot $DotnetRoot

# This process only (children inherit it); nothing persistent.
$env:DOTNET_ROOT = $DotnetRoot
$env:PATH = "$DotnetRoot;$env:PATH"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'

$checkout = Split-Path -Parent $PSScriptRoot
$project = Join-Path $PSScriptRoot 'loot-table\Lifestone.LootTable.csproj'
$bin = Join-Path $checkout 'cache\loot-table\bin'
$tool = Join-Path $bin 'Lifestone.LootTable.dll'

# The tool's own sources, and the client's it calls (the grounds, the payout and the table are Lifestone.Client's own).
$sources = @(Get-ChildItem (Join-Path $PSScriptRoot 'loot-table') -File | Where-Object { $_.Extension -in '.cs', '.csproj' })
foreach ($referenced in 'Lifestone.Client', 'Lifestone.Data', 'Lifestone.Net') {
    $sources += Get-ChildItem (Join-Path $checkout "src\$referenced") -Recurse -File | Where-Object { $_.Extension -in '.cs', '.csproj', '.json' -and $_.FullName -notmatch '\\(bin|obj)\\' }
}
$newestSource = $sources | Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1
if ($Rebuild -or -not (Test-Path $tool) -or (Get-Item $tool).LastWriteTimeUtc -lt $newestSource.LastWriteTimeUtc) {
    $log = Join-Path $checkout 'cache\loot-table\build.log'
    New-Item -ItemType Directory -Force (Split-Path -Parent $log) | Out-Null
    & (Join-Path $DotnetRoot 'dotnet.exe') build $project --disable-build-servers -c Release -o $bin *> $log
    if ($LASTEXITCODE -ne 0) {
        Get-Content $log -Tail 20 | Write-Host
        throw "loot-table did not build (the log: $log)"
    }
}

Push-Location $checkout
try {
    & (Join-Path $DotnetRoot 'dotnet.exe') $tool @Arguments
    exit $LASTEXITCODE
}
finally {
    Pop-Location
}

<#
.SYNOPSIS
    Builds the Lifestone MCP server into a folder of its own under cache\mcp\, so a running server never blocks a rebuild.

.DESCRIPTION
    A running `dotnet Lifestone.Mcp.dll` holds its assemblies open, so building over the folder it runs from fails. This script
    builds src\Lifestone.Mcp into cache\mcp\<UTC stamp>-<short commit>\ (docs/instructions.md section 7, "Starting and rebuilding
    the server"), prints the dll's path, writes it to cache\mcp\current.txt (which tools\mcp.cmd starts), and keeps the newest -Keep
    folders. A folder a running process names on its command line is never removed.

    The build runs at BelowNormal priority with the .NET first-run settings of CLAUDE.md ("Machine safety comes first").

.EXAMPLE
    pwsh -File tools\mcp-publish.ps1
#>
[CmdletBinding()]
param(
    [int] $Keep = 5
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
if ($IsWindows) { (Get-Process -Id $PID).PriorityClass = 'BelowNormal' }

$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
Import-Module "$PSScriptRoot/lib/Toolchain.psm1" -DisableNameChecking
$env:DOTNET_ROOT = Find-LifestoneDotnetRoot
$env:PATH = "$env:DOTNET_ROOT$([IO.Path]::PathSeparator)$env:PATH"

$commit = (git -C $repo rev-parse --short HEAD).Trim()
$dirty = if ((git -C $repo status --porcelain -- src/Lifestone.Mcp src/Lifestone.Client) -ne $null) { '-dirty' } else { '' }
$stamp = [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss')
$root = Join-Path $repo 'cache\mcp'
$out = Join-Path $root "$stamp-$commit$dirty"
New-Item -ItemType Directory -Force -Path $out | Out-Null

& dotnet build (Join-Path $repo 'src\Lifestone.Mcp\Lifestone.Mcp.csproj') --disable-build-servers -nologo -v quiet -o $out
if ($LASTEXITCODE -ne 0) {
    Remove-Item -Recurse -Force $out
    Write-Error "mcp-publish: the build failed (exit $LASTEXITCODE); nothing was published"
}

$dll = Join-Path $out 'Lifestone.Mcp.dll'
if (-not (Test-Path $dll)) {
    Write-Error "mcp-publish: the build wrote no Lifestone.Mcp.dll to $out"
}

# The folders a running process names on its command line stay.
# Without Windows process inspection, leave prior publications alone.
$old = @()
if ($IsWindows) {
    $inUse = @(Get-CimInstance Win32_Process -Filter "Name = 'dotnet.exe'" | Where-Object { $_.CommandLine } | ForEach-Object { $_.CommandLine })
    $old = Get-ChildItem -Directory $root | Sort-Object Name -Descending | Select-Object -Skip $Keep
}
foreach ($folder in $old) {
    $held = $inUse | Where-Object { $_.Replace('/', '\') -like "*$($folder.FullName)*" }
    if ($held) {
        Write-Host "mcp-publish: kept $($folder.Name): a running server uses it"
        continue
    }

    Remove-Item -Recurse -Force $folder.FullName
}

# tools\mcp.cmd starts whatever this names: a client started after this line runs the new build.
Set-Content -Path (Join-Path $root 'current.txt') -Value $dll -Encoding utf8NoBOM -NoNewline

Write-Host "mcp-publish: built $commit$dirty (cache\mcp\current.txt names it)"
Write-Output $dll

<#
.SYNOPSIS
    Starts the owner's gear page: the Lifestone MCP server alone, serving her paper doll on http://127.0.0.1:<port>/.

.DESCRIPTION
    Publishes the MCP server (tools\mcp-publish.ps1, so a running server never blocks the build), then runs it with
    --mcp-web-only --mcp-role=owner --mcp-web=<port> over the linked worktrees' cache\avatar folders (or one -RunDir) at BelowNormal priority, in this window,
    until Ctrl+C (docs/gear-page.md). The page binds 127.0.0.1 only.

    To reach it from the owner's other devices, the owner runs `tailscale serve --bg <port>` once, themselves: this script prints
    that line and never runs it, and changes no Tailscale, firewall or system setting.

.PARAMETER Port
    The port on 127.0.0.1 (default 8787).

.PARAMETER RunDir
    One run folder to read, overriding automatic discovery across linked worktrees.

.PARAMETER BotDir
    The buff bot's desk folder (server\runtime\buffbot\desk), so the page lists what Koji holds for her and can ask him to drop it.

.PARAMETER LiveMatch
    The text her game's command line holds, which names the window the live view captures (default account=qwinnie). The live view
    runs tools\live-view.ps1 while someone has the Stats tab open (docs/gear-page.md, "The live view").

.PARAMETER NoLive
    Starts the page without the live view.

.PARAMETER NoPublish
    Starts the build cache\mcp\current.txt names, with no new publish.

.EXAMPLE
    pwsh -File tools\gear-page.ps1
#>
[CmdletBinding()]
param(
    [ValidateRange(1, 65535)] [int] $Port = 8787,
    [string] $RunDir,
    [string] $BotDir,
    [string] $LiveMatch = 'account=qwinnie',
    [switch] $NoLive,
    [switch] $NoPublish
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
(Get-Process -Id $PID).PriorityClass = 'BelowNormal' # the server started below inherits it

$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$dotnet = 'dotnet'
$userDotnet = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet'
if (Test-Path (Join-Path $userDotnet 'dotnet.exe')) {
    $env:DOTNET_ROOT = $userDotnet
    $env:PATH = "$userDotnet;$env:PATH"
    $dotnet = Join-Path $userDotnet 'dotnet.exe'
}

if ($NoPublish) {
    $current = Join-Path $repo 'cache\mcp\current.txt'
    if (-not (Test-Path $current)) {
        Write-Error "gear-page: no published build (cache\mcp\current.txt): run without -NoPublish"
    }

    $dll = (Get-Content -Raw $current).Trim()
} else {
    $dll = (& pwsh -NoProfile -File (Join-Path $PSScriptRoot 'mcp-publish.ps1') | Select-Object -Last 1)
    if ($LASTEXITCODE -ne 0 -or -not $dll -or -not (Test-Path $dll)) {
        Write-Error "gear-page: the publish failed; nothing was started"
    }
}

$arguments = @($dll, '--mcp-web-only', '--mcp-role=owner', "--mcp-web=$Port")
if ($RunDir) {
    $arguments += "--mcp-run-dir=$RunDir"
} else {
    $localRoot = Join-Path $repo 'cache\avatar'
    $arguments += "--mcp-runs-root=$localRoot"
    $runRoots = @($localRoot)
    if (Get-Command git -CommandType Application -ErrorAction SilentlyContinue) {
        $listed = & git -C $repo worktree list --porcelain -z 2>$null
        if ($LASTEXITCODE -eq 0) {
            $recordSeparator = [string][char]0 + [char]0
            foreach ($record in ($listed -join "`n").Split($recordSeparator)) {
                $fields = $record.Split([char]0)
                if ($fields[0].StartsWith('worktree ', [StringComparison]::Ordinal) -and
                    $fields -notcontains 'bare' -and
                    -not ($fields -like 'prunable*')) {
                    $runRoots += Join-Path $fields[0].Substring(9) 'cache\avatar'
                }
            }
        }
    }

    foreach ($root in $runRoots) {
        $arguments += "--mcp-web-run-root=$root"
    }
}

if ($BotDir) {
    $arguments += "--mcp-bot-dir=$BotDir"
}

if (-not $NoLive) {
    $arguments += "--mcp-live-script=$(Join-Path $PSScriptRoot 'live-view.ps1')"
    $arguments += "--mcp-live-match=$LiveMatch"
}

Write-Host "gear-page: open http://127.0.0.1:$Port/ on this machine"
Write-Host "gear-page: to reach it from your own devices on your tailnet, run this once yourself (it serves HTTPS to tailnet users only):"
Write-Host "    tailscale serve --bg $Port"
Write-Host "gear-page: then put the tailnet name and your login in server\runtime\gear-page.json (docs/gear-page.md, ""Settings"")"
Write-Host "gear-page: Ctrl+C stops the page"

Push-Location $repo
try {
    & $dotnet @arguments
    exit $LASTEXITCODE
} finally {
    Pop-Location
}

<#
.SYNOPSIS
    Writes Dora's batch lists, one a level, for one machine (docs/session.md section 221, "The lists").

.DESCRIPTION
    -Machine pc: the generated dungeons, which need this machine's cache. For each level, the newest ranking under -RankingRoot (<run key>/level-<N>/fit.md) is read, its dungeons are taken in
    order, each is mapped by its landblock to the generated ground 'auto-<map key>' of the grounds folder made from that ranking, and the first -Take whose proof stands make the list
    pc-level-<N>.txt. A level with no ranking, or no grounds made from it, is named and skipped.

    -Machine mac: the hand grounds, committed profiles with nothing generated. For each level, every hand ground that is the ground or an alternate of a rung of ladder/war-mage.json whose band
    holds the level makes the list mac-level-<N>.txt.

    Each line is 'level-<N> | <ground> | <minutes> | <overrides>', the template tools/templates/dora/level-<N>.json. Each written list is read back by the batch runner's own reader. It reads files
    only: it starts nothing and reads no database.

      pwsh -File tools/dora-lists.ps1 -Machine pc -Levels 40,60,80,100 -Out cache/dora-lists
      pwsh -File tools/dora-lists.ps1 -Machine mac -Levels 40,60,80,100,120 -Out cache/dora-lists

.PARAMETER RankingRoot
    Dora's dungeon-fit runs. Default: cache/dungeon-fit/runs/Dora of the main checkout.

.PARAMETER GroundsDir
    Her generated grounds: a folder of cache keys (cache/auto-ground/Dora of the main checkout, the default) or one cache key's folder.
#>
[CmdletBinding(PositionalBinding = $false)]
param(
    [Parameter(Mandatory)] [ValidateSet('pc', 'mac')] [string] $Machine,
    [string[]] $Levels = @('40', '60', '80', '100'),
    [Parameter(Mandatory)] [string] $Out,
    [string] $RankingRoot = '',
    [string] $GroundsDir = '',
    [ValidateRange(1, 1440)] [int] $Minutes = 20,
    [string] $Overrides = 'gates=ignore restock=grant leave_after_retreats=3 loot=on pick=file',
    [ValidateRange(1, 99)] [int] $Take = 15
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repoRoot = Split-Path -Parent $PSScriptRoot
Import-Module (Join-Path $PSScriptRoot 'lib/Toolchain.psm1') -Force
Import-Module (Join-Path $PSScriptRoot 'lib/DoraBatch.psm1') -Force
Import-Module (Join-Path $PSScriptRoot 'lib/DoraLists.psm1') -Force

$main = Get-LifestoneMainCheckout -RepoRoot $repoRoot
if (-not $main) { $main = $repoRoot }
if (-not $RankingRoot) { $RankingRoot = Join-Path $main 'cache/dungeon-fit/runs/Dora' }
if (-not $GroundsDir) { $GroundsDir = Join-Path $main 'cache/auto-ground/Dora' }
# -File passes '40,60' as one word: the levels are split on commas here.
$levelWords = @($Levels | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$bad = @($levelWords | Where-Object { $_ -notmatch '^\d+$' })
if ($bad.Count -gt 0) { Write-Host "[lists] REFUSED: -Levels $($bad -join ', ') is no level"; exit 2 }
$levelList = @($levelWords | ForEach-Object { [int]$_ })
$templates = Join-Path $PSScriptRoot 'templates/dora'
$client = Join-Path $repoRoot 'src/Lifestone.Client'
$profilesDir = Join-Path $client 'Session/Grounds/profiles'
$ladderPath = Join-Path $client 'Session/Grounds/ladder/war-mage.json'
$topLevel = [int]((Get-Content -LiteralPath $ladderPath -Raw | ConvertFrom-Json).rungs | ForEach-Object { $_.band.to } | Measure-Object -Maximum).Maximum

New-Item -ItemType Directory -Force -Path $Out | Out-Null
$Out = [IO.Path]::GetFullPath($Out)
$walkCode = if ($Machine -eq 'pc') { Get-DoraWalkCode -ClientProject (Join-Path $client 'Lifestone.Client.csproj') } else { '' }
if ($walkCode) { Write-Host "[lists] this checkout's walk code: $($walkCode.Substring(0, 12))" }

$skipped = @()
foreach ($level in $levelList) {
    $template = Join-Path $templates "level-$level.json"
    if (-not (Test-Path -LiteralPath $template -PathType Leaf)) { $skipped += "level ${level}: no template $template"; Write-Host "[lists] $($skipped[-1])"; continue }
    $read = Read-DoraTemplate -Path $template -TopLevel $topLevel
    if ($read.Level -ne $level) { $skipped += "level ${level}: $template says level $($read.Level)"; Write-Host "[lists] $($skipped[-1])"; continue }

    $comments = @("Dora's batch for the $Machine at level $level, written by tools/dora-lists.ps1 at $([datetime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ')) (docs/session.md section 221)")
    $run = ''
    if ($Machine -eq 'pc') {
        $ranking = Find-DoraRanking -RankingRoot $RankingRoot -Level $level
        if ($null -eq $ranking) { $skipped += "level ${level}: no ranking under $RankingRoot (<run key>/level-$level/fit.md): tools/dungeon-fit.ps1 -Her Dora -Level $level makes one"; Write-Host "[lists] $($skipped[-1])"; continue }
        $folder = Find-DoraGroundsFolder -GroundsDir $GroundsDir -Level $level -RunKey $ranking.RunKey
        if (-not $folder.Folder) { $skipped += "level ${level}: $($folder.Why)"; Write-Host "[lists] $($skipped[-1])"; continue }
        $picked = Get-DoraPcGrounds -RankingPath $ranking.Path -Folder $folder.Folder -ProfilesDir $profilesDir -WalkCode $walkCode -Take $Take
        $comments += "ranking: $($ranking.Path)", "grounds: $($folder.Folder)"
        $run = "run: pwsh -File tools/dora-batch.ps1 -List <this file> -GroundsDir `"$($folder.Folder)`""
    }
    else {
        $picked = Get-DoraMacGrounds -LadderPath $ladderPath -ProfilesDir $profilesDir -Level $level
        $comments += 'grounds: the hand grounds of ladder/war-mage.json whose rung holds the level'
        $run = 'run: pwsh -File tools/dora-batch.ps1 -List <this file>'
    }
    $comments += $run
    $comments += @($picked.Notes | ForEach-Object { "passed over: $_" })
    if ($picked.Grounds.Count -eq 0) {
        $skipped += "level ${level}: no ground to test"
        Write-Host "[lists] $($skipped[-1])"
        foreach ($n in $picked.Notes) { Write-Host "    passed over: $n" }
        continue
    }

    $path = Join-Path $Out "$Machine-level-$level.txt"
    [IO.File]::WriteAllText($path, (New-DoraListText -Level $level -Grounds $picked.Grounds -Minutes $Minutes -Overrides $Overrides -Comments $comments), [Text.UTF8Encoding]::new($false))
    # The list read back by the runner's own reader: a line it refuses is this tool's fault.
    $check = Read-DoraBatchList -Path $path -TemplatesFolder $templates
    if ($check.Problems.Count -gt 0 -or $check.Tests.Count -ne $picked.Grounds.Count) { throw "lists: $path does not read back as $($picked.Grounds.Count) tests: $($check.Problems -join '; ')" }
    Write-Host "[lists] level ${level}: $path, $($picked.Grounds.Count) test(s): $($picked.Grounds -join ', ')"
    foreach ($n in $picked.Notes) { Write-Host "    passed over: $n" }
}

if ($skipped.Count -gt 0) { Write-Host "[lists] skipped $($skipped.Count) level(s); named above"; exit 1 }
exit 0

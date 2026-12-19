# tools\dora-lists.ps1's pure parts (docs/session.md section 221, "The lists"): Dora's batch lists, one a level and a machine. The PC's are the top dungeons of her ranking at that level whose
# generated ground may be hunted; the Mac's are the hand grounds whose ladder range covers the level. Nothing here starts a process or reads the backend.

Set-StrictMode -Version Latest

Import-Module (Join-Path $PSScriptRoot 'Dora.psm1') -Force

function Get-DoraSha256Hex([byte[]] $Bytes) { return [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($Bytes)) }

function Get-DoraWalkCode {
    <#
      This checkout's walk code, as the build embeds it (GeneratedGrounds.WalkCode; docs/session.md section 217.4): each LifestoneWalkProofSource of -ClientProject hashed as 'path=SHA-256', the path as
      MSBuild names the item (the include's folder as written, then the path under it) with forward slashes, the lines in ordinal order joined by a line feed, and the SHA-256 of that text.
    #>
    param([string] $ClientProject)
    [xml] $project = Get-Content -LiteralPath $ClientProject -Raw
    $folder = Split-Path -Parent ([IO.Path]::GetFullPath($ClientProject))
    $includes = @($project.SelectNodes('//*[local-name()="LifestoneWalkProofSource"]') | ForEach-Object { $_.GetAttribute('Include') -split ';' } | Where-Object { $_ })
    if ($includes.Count -eq 0) { throw "walk code: $ClientProject names no LifestoneWalkProofSource" }
    $lines = [Collections.Generic.List[string]]::new()
    foreach ($include in $includes) {
        $segments = @($include.Replace('\', '/') -split '/')
        $star = -1
        for ($i = 0; $i -lt $segments.Count; $i++) { if ($segments[$i].Contains('*')) { $star = $i; break } }
        if ($star -lt 0) {
            $path = Join-Path $folder ($segments -join '/')
            if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "walk code: $include of $ClientProject is no file" }
            $lines.Add(($segments -join '/') + '=' + (Get-DoraSha256Hex ([IO.File]::ReadAllBytes($path))))
            continue
        }
        $base = ($segments[0..($star - 1)] -join '/')
        $recurse = $segments[$star] -eq '**'
        $filter = $segments[-1]
        $root = [IO.Path]::GetFullPath((Join-Path $folder $base))
        if (-not (Test-Path -LiteralPath $root -PathType Container)) { continue }
        $files = if ($recurse) { Get-ChildItem -LiteralPath $root -Recurse -File -Filter $filter } else { Get-ChildItem -LiteralPath $root -File -Filter $filter }
        foreach ($file in $files) {
            $under = [IO.Path]::GetRelativePath($root, $file.FullName).Replace('\', '/')
            $lines.Add("$base/$under=" + (Get-DoraSha256Hex ([IO.File]::ReadAllBytes($file.FullName))))
        }
    }
    $sorted = [string[]]$lines.ToArray()
    [Array]::Sort($sorted, [StringComparer]::Ordinal)
    return Get-DoraSha256Hex ([Text.Encoding]::UTF8.GetBytes(($sorted -join "`n")))
}

function Read-DoraFitRanking {
    <#
      A dungeon-fit report's ranking (fit.md, docs/dungeon-fit.md "What it does"): the rows of its table 'The N best of the M dungeons she can run', in order, each @{ Rank; Name; Landblock (four hex
      digits, lower case) }. Throws by name on a file with no such table.
    #>
    param([string] $Path)
    $rows = @()
    $inTable = $false
    foreach ($line in (Get-Content -LiteralPath $Path)) {
        if ($line -match '^## The \d+ best of the \d+ (?:dungeon candidates before travel|dungeons she can run)') { $inTable = $true; continue }
        if (-not $inTable) { continue }
        if ($line -match '^## ') { break }
        if ($line -match '^\|\s*(\d+)\s*\|\s*(.+?)\s*\(0x([0-9A-Fa-f]{4})\)\s*\|') { $rows += @{ Rank = [int]$Matches[1]; Name = $Matches[2]; Landblock = $Matches[3].ToLowerInvariant() } }
    }
    if ($rows.Count -eq 0) { throw "ranking: $Path holds no table 'The N best of the M dungeons she can run'" }
    return $rows
}

function Find-DoraRanking {
    <# The newest ranking of -Level under -RankingRoot (<run key>/level-<N>/fit.md, by its write time): @{ Path; RunKey }, or $null when there is none. #>
    param([string] $RankingRoot, [int] $Level)
    if (-not (Test-Path -LiteralPath $RankingRoot -PathType Container)) { return $null }
    $newest = @(Get-ChildItem -LiteralPath $RankingRoot -Directory | ForEach-Object { Join-Path (Join-Path $_.FullName "level-$Level") 'fit.md' } | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } |
            ForEach-Object { Get-Item -LiteralPath $_ } | Sort-Object LastWriteTimeUtc -Descending) | Select-Object -First 1
    if ($null -eq $newest) { return $null }
    return @{ Path = $newest.FullName; RunKey = $newest.Directory.Parent.Name }
}

function Get-DoraGroundsFolderKey {
    <# The cache key a generated grounds' folder was made for, read from its first proof: @{ Level; RunKey }, or $null when the folder holds no proof that names them. #>
    param([string] $Folder)
    foreach ($proof in @(Get-ChildItem -LiteralPath $Folder -Directory -Filter 'auto-*' | ForEach-Object { Join-Path $_.FullName "$($_.Name).proof.json" } | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf })) {
        try { $json = Get-Content -LiteralPath $proof -Raw | ConvertFrom-Json } catch { continue }
        $key = Get-DoraField $json 'cache_key'
        if ($null -ne $key -and $key.PSObject.Properties['level'] -and $key.PSObject.Properties['run_key']) { return @{ Level = [int]$key.level; RunKey = [string]$key.run_key } }
    }
    return $null
}

function Find-DoraGroundsFolder {
    <#
      The generated grounds made from a ranking: of -GroundsDir itself (a folder of 'auto-*' grounds) or each folder in it (cache/auto-ground/<her>/<cache key>, docs/session.md section 217.5), the newest
      whose proofs name -Level and the run whose key starts -RunKey. @{ Folder; Why }: Folder is '' and Why says what was found when none fits.
    #>
    param([string] $GroundsDir, [int] $Level, [string] $RunKey)
    if (-not (Test-Path -LiteralPath $GroundsDir -PathType Container)) { return @{ Folder = ''; Why = "no grounds folder $GroundsDir" } }
    $candidates = @(Get-Item -LiteralPath $GroundsDir) + @(Get-ChildItem -LiteralPath $GroundsDir -Directory | Where-Object { $_.Name -notlike 'auto-*' })
    $seen = @()
    $fits = @()
    foreach ($candidate in $candidates) {
        $key = Get-DoraGroundsFolderKey $candidate.FullName
        if ($null -eq $key) { continue }
        $seen += "$($candidate.Name) (level $($key.Level), run $($key.RunKey.Substring(0, [Math]::Min(12, $key.RunKey.Length))))"
        if ($key.Level -eq $Level -and $key.RunKey.StartsWith($RunKey, [StringComparison]::OrdinalIgnoreCase)) { $fits += $candidate }
    }
    $newest = @($fits | Sort-Object LastWriteTimeUtc -Descending) | Select-Object -First 1
    if ($newest) { return @{ Folder = $newest.FullName; Why = '' } }
    $found = if ($seen.Count -gt 0) { "the folders there are for: $($seen -join ', ')" } else { 'it holds no generated ground with a proof' }
    return @{ Folder = ''; Why = "no generated grounds in $GroundsDir for level $Level and run $RunKey ($found): tools/auto-ground.ps1 -Her Dora -Level $Level makes them" }
}

function Test-DoraGeneratedGround {
    <#
      Why a generated ground of -Folder may not be hunted, or '' when its proof stands: the profile's text is the one its proof was made for, the proof names no refusal (Get-DoraGround) and it was made by
      -WalkCode, this checkout's (GeneratedGrounds.WalkCodeRefusal). The land graph's version and the catalog's own reading of the profile are the game's checks and are not read here.
    #>
    param([string] $Folder, [string] $Key, [string] $ProfilesDir, [string] $WalkCode)
    $ground = Get-DoraGround -Key $Key -ProfilesDir $ProfilesDir -GroundsDir $Folder
    if (-not $ground.Found) { return "no profile $Key/$Key.json" }
    if (-not $ground.Generated) { return "a hand profile has the key $Key, and the hand file wins" }
    if ($ground.Refusal) { return $ground.Refusal }
    $proof = Get-Content -LiteralPath (Join-Path (Join-Path $Folder $Key) "$Key.proof.json") -Raw | ConvertFrom-Json
    $made = [string](Get-DoraField $proof 'walk_code')
    if ($made -ne $WalkCode) {
        $short = if ($made) { $made.Substring(0, [Math]::Min(12, $made.Length)) } else { 'none' }
        return "stale-walk-proof: the proof was made by walk code $short and this checkout's is $($WalkCode.Substring(0, 12)) (tools/auto-ground.ps1 -Reprove re-proves it)"
    }
    return ''
}

function Get-DoraPcGrounds {
    <#
      The PC's grounds at a level: the ranking's dungeons in order, each mapped by its landblock to the generated ground 'auto-<map key>' of -Folder whose key ends in it, the first -Take whose proof
      stands. @{ Grounds = @(keys); Notes = @(each dungeon passed over and why) }.
    #>
    param([string] $RankingPath, [string] $Folder, [string] $ProfilesDir, [string] $WalkCode, [int] $Take = 15)
    $result = @{ Grounds = @(); Notes = @() }
    $keys = @(Get-ChildItem -LiteralPath $Folder -Directory -Filter 'auto-*' | ForEach-Object { $_.Name })
    foreach ($row in (Read-DoraFitRanking -Path $RankingPath)) {
        if ($result.Grounds.Count -ge $Take) { break }
        $named = "#$($row.Rank) $($row.Name) (0x$($row.Landblock.ToUpperInvariant()))"
        $matching = @($keys | Where-Object { $_ -match "-$($row.Landblock)$" })
        if ($matching.Count -eq 0) { $result.Notes += "$named`: no generated ground auto-*-$($row.Landblock) in the folder"; continue }
        if ($matching.Count -gt 1) { $result.Notes += "$named`: $($matching.Count) generated grounds end in $($row.Landblock) ($($matching -join ', ')); none is taken"; continue }
        $why = Test-DoraGeneratedGround -Folder $Folder -Key $matching[0] -ProfilesDir $ProfilesDir -WalkCode $WalkCode
        if ($why) { $result.Notes += "$named`: $($matching[0]) may not be hunted: $why"; continue }
        $result.Grounds += $matching[0]
    }
    if ($result.Grounds.Count -lt $Take) { $result.Notes += "only $($result.Grounds.Count) of the $Take asked stand among the ranking's dungeons" }
    return $result
}

function Get-DoraMacGrounds {
    <#
      The Mac's grounds at a level: every hand ground (a profile in -ProfilesDir) that is the ground or an alternate of a ladder rung whose band holds the level (ladder/war-mage.json), in the ladder's
      order, each once. A pending alternate and a ground with no profile are named in Notes, not taken. @{ Grounds = @(keys); Notes = @() }.
    #>
    param([string] $LadderPath, [string] $ProfilesDir, [int] $Level)
    $result = @{ Grounds = @(); Notes = @() }
    $ladder = Get-Content -LiteralPath $LadderPath -Raw | ConvertFrom-Json
    foreach ($rung in $ladder.rungs) {
        if ($Level -lt [int]$rung.band.from -or $Level -gt [int]$rung.band.to) { continue }
        $entries = @()
        if ($rung.ground) { $entries += @{ Ground = [string]$rung.ground; Pending = [bool]$rung.pending } }
        foreach ($alternate in @($rung.alternates)) { if ($alternate -and $alternate.ground) { $entries += @{ Ground = [string]$alternate.ground; Pending = [bool]$alternate.pending } } }
        foreach ($entry in $entries) {
            if ($result.Grounds -contains $entry.Ground) { continue }
            if ($entry.Pending) { $result.Notes += "$($entry.Ground) (rung $($rung.key)) is pending on the ladder"; continue }
            if ($entry.Ground -like 'auto-*' -or -not (Test-Path -LiteralPath (Join-Path $ProfilesDir "$($entry.Ground).json") -PathType Leaf)) { $result.Notes += "$($entry.Ground) (rung $($rung.key)) has no hand profile"; continue }
            $result.Grounds += $entry.Ground
        }
    }
    if ($result.Grounds.Count -eq 0) { $result.Notes += "no rung of the ladder holds a hand ground at level $Level" }
    return $result
}

function New-DoraListText {
    <# A batch list's text (docs/session.md section 221, "The list"): the comment lines, then one line a ground, 'level-<N> | <ground> | <minutes> | <overrides>'. #>
    param([int] $Level, [string[]] $Grounds, [int] $Minutes, [string] $Overrides, [string[]] $Comments = @())
    $lines = @($Comments | ForEach-Object { "# $_" })
    foreach ($g in $Grounds) { $lines += "level-$Level | $g | $Minutes | $Overrides".TrimEnd(' ', '|') }
    return ($lines -join "`n") + "`n"
}

Export-ModuleMember -Function Get-DoraWalkCode, Read-DoraFitRanking, Find-DoraRanking, Get-DoraGroundsFolderKey, Find-DoraGroundsFolder, Test-DoraGeneratedGround, Get-DoraPcGrounds, Get-DoraMacGrounds, New-DoraListText

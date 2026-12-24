<#
.SYNOPSIS
    Saves a character to a file, shows a file, grows a file to another level, or loads a file as a character (docs/character-file.md; docs/session.md section 219).

.DESCRIPTION
    save   Writes a character as last saved in the shard to one JSON file, by read-only SELECTs only (tools\lib\CharacterFile.psm1): its sheet (level, experience, innate attributes, the experience spent on each
           attribute, vital and skill, skill training and specialisation, credits, augmentations and luminance), its spellbook, every worn or wielded item with its slot, every pack and everything in it in order, each
           item's full property rows (int, int64, float, bool, string, data id, instance id, and the spells on it). The account and its password are never read. The file says what it does not carry. Default
           file: cache\characters\<name>-<UTC stamp>.json (cache\ is gitignored; a character file is never committed).
    show   Prints what a file holds.
    grow   Writes a new file of the same character at another level: the experience, the ranks, the trained skills and the spells the plan of its kind gives there, and everything it holds and wears as it is. The built
           headless host grows it (--dora-grow) from the file and the dats, by the kind and the buff bot of the source's settings file as a load of it would be made (docs/character-file.md, "Growing a file"). -Item puts on
           items the source does not have, read from the world database by SELECTs only. The new file says in words that it was grown and from what. Nothing is built or loaded, and the file it grows is not changed.
    load   Creates a character from a file, through the server mod's verbs only (no database write): tools\dora.ps1 -FromFile builds it (the build's own steps grant the stats and build the items from the file's
           rows), then the launcher compares the new character's saved sheet and items with the file, row by row, and names every difference. The default is Dora on the account dora, which her runs replace each time.
           Any other name or account makes a NEW test character, which is the owner's decision (CLAUDE.md, Accounts): an agent runs such a load only on the owner's word in chat, and -Allow says that it has it.
           The name is -Name, else the file's name; a name that is taken or that ACE's name check would refuse is renamed by the rule printed by -Rule, and the old and new names are logged.

.PARAMETER Character
    save: the character's name.

.PARAMETER Out
    save and grow: the file to write. Default cache\characters\<name>-<UTC stamp>.json (a grown one: <name>-L<level>-<UTC stamp>.json) under this checkout. A file inside the checkout must be one git ignores; an existing file is refused.

.PARAMETER File
    show, grow and load: the character file.

.PARAMETER Level
    grow: the level, from the one its credits have trained every skill the file has trained to the top of its kind's ladder.

.PARAMETER Item
    grow: items of the world the file's character wears, each <weenie id>@<slot> (the slot as ACE's EquipMask, 0x200000 the shield, 0x100000 a melee weapon), several joined by commas. What it wore there, or held in the same
    hand, goes to its main pack. A slot the item is not worn at, and a level it needs that is over -Level, are refused by name.

.PARAMETER Account
    load: the account the character is made on: dora (default) or test-tools, the accounts whose characters the owner lets agents grant (the server mod's item build refuses every other).

.PARAMETER Name
    load: the new character's name. Default: Dora on the account dora, else the file's name. See the rename rule (-Rule).

.PARAMETER Allow
    load: says that the owner has given the word for a load that makes a new test character (another name or account than Dora on dora). Without it such a load is refused by name.

.PARAMETER Rule
    Prints the rename rule and exits.

.PARAMETER Plan
    load: prints the name it would take and the launcher's command, and starts nothing.

.PARAMETER Tag
    load: the run's folder name under cache\dora (default dora-<UTC time>).

.EXAMPLE
    pwsh -File tools\character-file.ps1 save -Character Qwinnie

.EXAMPLE
    pwsh -File tools\character-file.ps1 show -File cache\characters\Qwinnie-20261218T020000Z.json

.EXAMPLE
    pwsh -File tools\character-file.ps1 grow -File cache\characters\Hazzard-20261224T022422Z.json -Level 20 -Item 24598@0x100000,1457@0x200000

.EXAMPLE
    pwsh -File tools\character-file.ps1 load -File cache\characters\Qwinnie-20261218T020000Z.json
#>
[CmdletBinding()]
param(
    [Parameter(Position = 0)] [ValidateSet('save', 'show', 'grow', 'load')] [string] $Action = '',
    [ValidatePattern('^([A-Za-z][A-Za-z0-9 ''-]{0,31})?$')] [string] $Character = '',
    [string] $Out = '',
    [string] $File = '',
    [ValidateRange(0, 275)] [int] $Level = 0,
    [string[]] $Item = @(),
    [ValidateSet('dora', 'test-tools')] [string] $Account = 'dora',
    [ValidatePattern('^([A-Za-z][A-Za-z0-9 ''-]{0,31})?$')] [string] $Name = '',
    [switch] $Allow,
    [switch] $Rule,
    [switch] $Plan,
    [ValidatePattern('^([A-Za-z0-9][A-Za-z0-9_.-]{0,63})?$')] [string] $Tag = ''
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
Import-Module (Join-Path $PSScriptRoot 'lib/Toolchain.psm1') -Force -DisableNameChecking
Import-Module (Join-Path $PSScriptRoot 'lib/CharacterFile.psm1') -Force -DisableNameChecking
$mainRoot = Get-LifestoneMainCheckout -RepoRoot $repoRoot # where the characters' settings files are (Get-ClimbUserDataFolder)
if (-not $mainRoot) { $mainRoot = $repoRoot }

function Stop-CharacterFile([string] $Why) { Write-Host "[character-file] REFUSED: $Why"; exit 1 }

if ($Rule) { Get-CharacterNameRuleText | ForEach-Object { Write-Host $_ }; exit 0 }
if (-not $Action) { Stop-CharacterFile 'give save, show, grow or load (see Get-Help tools\character-file.ps1)' }
if ($Action -ne 'grow' -and ($Level -or $Item.Count)) { Stop-CharacterFile '-Level and -Item are grow''s' }

function Get-ReadShard {
    # The shard is read by the read-only cnf, through the backend's own helper; the backend is only read, never started or stopped.
    $runtime = Find-LifestoneServerRuntime -RepoRoot $repoRoot
    Import-Module (Join-Path (Split-Path -Parent $runtime) 'lib/LifestoneServer.psm1') -Force -DisableNameChecking
    $script:cfg = Get-LsConfig
    return { param($sql, $database = 'ace_shard') Invoke-LsSql -Cfg $script:cfg -Cnf $script:cfg.AceCnf -Database $database -Sql $sql -AllowFailure -TimeoutSec 120 }
}

function Resolve-NewFile([string] $Wanted, [string] $Default) {
    # The path of a file to write: never one that exists, and inside the checkout only one that git ignores, for a character file is never committed.
    $path = [IO.Path]::GetFullPath($(if (-not $Wanted) { $Default } elseif ([IO.Path]::IsPathRooted($Wanted)) { $Wanted } else { Join-Path (Get-Location).ProviderPath $Wanted }))
    if (Test-Path -LiteralPath $path) { Stop-CharacterFile "$path exists; a $Action never overwrites a file (pick another -Out)" }
    if ($path.StartsWith(([IO.Path]::GetFullPath($repoRoot)).TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        & git -C $repoRoot check-ignore -q -- $path
        if ($LASTEXITCODE -ne 0) { Stop-CharacterFile "$path is inside the checkout and git does not ignore it: a character file is never committed (use cache\characters)" }
    }
    return $path
}

switch ($Action) {
    'save' {
        if (-not $Character) { Stop-CharacterFile 'save needs -Character <name>' }
        if ($File -or $Account -ne 'dora' -or $Name -or $Allow -or $Plan -or $Tag) { Stop-CharacterFile 'save takes -Character and -Out only' }
        $path = Resolve-NewFile $Out (Get-CharacterFileDefaultPath -RepoRoot $repoRoot -Name $Character)
        foreach ($module in 'AutopilotSettings', 'Climb', 'Dora') { Import-Module (Join-Path $PSScriptRoot "lib/$module.psm1") -Force -DisableNameChecking }
        $readShard = Get-ReadShard
        Write-Host "[character-file] save: reading $Character from the shard's tables $((Get-CharacterFileTables) -join ', ') (SELECTs only)"
        try { $sheet = Read-CharacterSheet -Name $Character -Invoke $readShard } catch { Stop-CharacterFile "save ${Character}: $($_.Exception.Message)" }
        $commit = ([string](& git -C $repoRoot rev-parse HEAD)).Trim()
        $charFile = New-CharacterFile -Sheet $sheet -Commit $commit -PlaysAs (Get-DoraSourceKind -Name $Character -Folder (Get-ClimbUserDataFolder -RepoRoot $mainRoot))
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $path) | Out-Null
        Set-Content -LiteralPath $path -Value (ConvertTo-CharacterFileJson -File $charFile) -Encoding utf8NoBOM
        # Check after: the file reads back as a character file, with the items the save counted.
        try { $back = Read-CharacterFile -Path $path } catch { Stop-CharacterFile "save ${Character}: the file just written does not read back: $($_.Exception.Message)" }
        if (@($back['items']).Count -ne @($sheet.items).Count -or $back['sheet']['level'] -ne $sheet.level) { Stop-CharacterFile "save ${Character}: the file just written does not hold what was read ($(@($back['items']).Count) of $(@($sheet.items).Count) items)" }
        Write-Host "[character-file] saved: $path ($([Math]::Round((Get-Item -LiteralPath $path).Length / 1KB, 1)) KB)"
        foreach ($line in (Format-CharacterFileSummary -File $back)) { Write-Host "[character-file] $line" }
        exit 0
    }
    'show' {
        if (-not $File) { Stop-CharacterFile 'show needs -File <file>' }
        try { $shown = Read-CharacterFile -Path $File } catch { Stop-CharacterFile $_.Exception.Message }
        foreach ($line in (Format-CharacterFileSummary -File $shown)) { Write-Host "[character-file] $line" }
        foreach ($n in @($shown['notCarried'])) { Write-Host "[character-file] not carried: $($n['field']): $($n['why'])" }
        exit 0
    }
    'grow' {
        if (-not $File -or $Level -lt 1) { Stop-CharacterFile 'grow needs -File <file> and -Level <level>' }
        if ($Character -or $Account -ne 'dora' -or $Name -or $Allow -or $Plan -or $Tag) { Stop-CharacterFile 'grow takes -File, -Level, -Item and -Out only' }
        foreach ($module in 'AutopilotSettings', 'Climb', 'Dora', 'BuildStamp') { Import-Module (Join-Path $PSScriptRoot "lib/$module.psm1") -Force -DisableNameChecking }
        $File = if ([IO.Path]::IsPathRooted($File)) { $File } else { Join-Path (Get-Location).ProviderPath $File }
        try { $grown = Read-CharacterFile -Path $File } catch { Stop-CharacterFile $_.Exception.Message }
        $path = Resolve-NewFile $Out (Get-CharacterFileDefaultPath -RepoRoot $repoRoot -Name "$($grown['source']['name'])-L$Level")
        $stamp = Test-LifestoneBuildStamp -RepoRoot $repoRoot -Target 'headless'
        if (-not $stamp.Ok) { Stop-CharacterFile $stamp.Refusal }
        # The items first: the plan reads what is worn, for the price of the spells cast on it.
        $asked = @(@($Item) -split ',' | Where-Object { $_ } | ForEach-Object { if ($_ -notmatch '^\s*(\d+)@(0x[0-9A-Fa-f]+|\d+)\s*$') { Stop-CharacterFile "-Item '$_' is not <weenie id>@<slot> (1457@0x200000)" }; @{ Wcid = [uint32]$Matches[1]; Slot = [uint32]$Matches[2] } })
        if ($asked.Count) {
            $read = & (Get-ReadShard) (Get-CharacterFileWorldSql -Wcid @($asked.Wcid)) 'ace_world'
            if ($read.ExitCode -ne 0) { Stop-CharacterFile "the world database could not be read for -Item: $("$($read.StdErr)".Trim())" }
            $world = @{}; foreach ($i in (ConvertFrom-CharacterFileRows -Rows ("$($read.StdOut)" -split "`r?`n") -Name 'the world').items) { $world[[uint32]$i.wcid] = $i }
            $put = @()
            foreach ($a in $asked) {
                if (-not $world.ContainsKey($a.Wcid)) { Stop-CharacterFile "-Item: the world has no weenie $($a.Wcid)" }
                try { $put += @(Add-CharacterFileItem -File $grown -Item $world[$a.Wcid] -Slot $a.Slot) } catch { Stop-CharacterFile "-Item: $($_.Exception.Message)" }
            }
            foreach ($line in $put) { Write-Host "[character-file] grow: $line" }
            if (-not $grown['grown']) { $grown['grown'] = [ordered]@{ items = @() } } # a file grown before keeps what it says of its save
            $grown['grown']['items'] = @(@($grown['grown']['items']) + $put | Where-Object { $_ })
        }
        try { $settings = New-DoraCopySettings -File $grown -Folder (Get-ClimbUserDataFolder -RepoRoot $mainRoot) -Template (Join-Path $PSScriptRoot 'templates/Autopilot-Dora.ini') } catch { Stop-CharacterFile $_.Exception.Message }
        # The file with its items and the settings stand in a scratch folder; the file keeps its own name there, which the grown one gives as what it was grown from.
        $scratch = Join-Path ([IO.Path]::GetTempPath()) "lifestone-character-grow-$PID"
        New-Item -ItemType Directory -Force -Path $scratch, (Split-Path -Parent $path) | Out-Null
        Push-Location $repoRoot
        try {
            $from = Join-Path $scratch (Split-Path -Leaf $File)
            Set-Content -LiteralPath $from -Value (ConvertTo-CharacterFileJson -File $grown) -Encoding utf8NoBOM
            Set-Content -LiteralPath (Join-Path $scratch 'Autopilot.ini') -Value $settings.Text -NoNewline -Encoding utf8NoBOM
            $env:DOTNET_ROOT = Find-LifestoneDotnetRoot; $env:PATH = "$env:DOTNET_ROOT$([IO.Path]::PathSeparator)$env:PATH"
            $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'; $env:DOTNET_NOLOGO = '1'; $env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'; $env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
            & dotnet run --disable-build-servers --no-build --project src/Lifestone.Headless -- --scenario=dora-build --account=dora "--dora-level=$Level" "--dora-file=$from" "--dora-grow=$path" "--settings-file=$(Join-Path $scratch 'Autopilot.ini')" 2>&1 |
                ForEach-Object { Write-Host "[character-file] host: $_" }
            $hostExit = $LASTEXITCODE
        }
        finally { Pop-Location; Remove-Item -LiteralPath $scratch -Recurse -Force }
        if ($hostExit -ne 0) { Stop-CharacterFile "the host refuses the growth (exit code $hostExit): its reason is above" }
        try { $back = Read-CharacterFile -Path $path } catch { Stop-CharacterFile "grow: the file just written does not read back: $($_.Exception.Message)" }
        if ([int]$back['sheet']['level'] -ne $Level -or @($back['items']).Count -ne @($grown['items']).Count) { Stop-CharacterFile "grow: the file just written is of level $($back['sheet']['level']) with $(@($back['items']).Count) of $(@($grown['items']).Count) items" }
        Write-Host "[character-file] grown: $path"
        foreach ($line in (Format-CharacterFileSummary -File $back)) { Write-Host "[character-file] $line" }
        exit 0
    }
    'load' {
        if (-not $File) { Stop-CharacterFile 'load needs -File <file>' }
        if ($Character -or $Out) { Stop-CharacterFile 'load takes -File, -Account, -Name, -Allow, -Plan and -Tag only' }
        $File = if ([IO.Path]::IsPathRooted($File)) { $File } else { Join-Path (Get-Location).ProviderPath $File }
        try { $loaded = Read-CharacterFile -Path $File } catch { Stop-CharacterFile $_.Exception.Message }
        # The name: -Name if given, else the file's. The default load is Dora on dora, whom the build replaces; any other name or account makes a NEW test character, the owner's decision (CLAUDE.md, Accounts).
        $wanted = if ($Name) { $Name } else { [string]$loaded['source']['name'] }
        $isDora = ($Account -eq 'dora' -and $wanted -ceq 'Dora')
        if (-not $isDora -and -not $Allow) {
            Stop-CharacterFile "loading '$($loaded['source']['name'])' as '$wanted' on the account $Account makes a NEW test character, which is the owner's decision (CLAUDE.md, Accounts): give -Name Dora to replace Dora on dora, or run this only on the owner's word in chat and give -Allow to say so"
        }
        $doraPs1 = Join-Path $PSScriptRoot 'dora.ps1'
        $arguments = @('-NoProfile', '-File', $doraPs1, '-FromFile', $File, '-Account', $Account, '-CharacterName', $wanted)
        if (-not $isDora) { $arguments += '-NewTestCharacter' }
        if ($Plan) { $arguments += '-Plan' }
        if ($Tag) { $arguments += @('-Tag', $Tag) }
        Write-Host "[character-file] load: tools\dora.ps1 $($arguments[3..($arguments.Count - 1)] -join ' ')"
        & (Get-Process -Id $PID).Path @arguments
        exit $LASTEXITCODE
    }
}

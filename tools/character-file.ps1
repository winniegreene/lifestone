<#
.SYNOPSIS
    Saves a character to a file, shows a file, or loads a file as a character (docs/character-file.md; docs/session.md section 219).

.DESCRIPTION
    save   Writes a character as last saved in the shard to one JSON file, by read-only SELECTs only (tools\lib\CharacterFile.psm1): its sheet (level, experience, innate attributes, the experience spent on each
           attribute, vital and skill, skill training and specialisation, credits, augmentations and luminance), its spellbook, every worn or wielded item with its slot, every pack and everything in it in order, each
           item's full property rows (int, int64, float, bool, string, data id, instance id, and the spells on it). The account and its password are never read. The file says what it does not carry. Default
           file: cache\characters\<name>-<UTC stamp>.json (cache\ is gitignored; a character file is never committed).
    show   Prints what a file holds.
    load   Creates a character from a file, through the server mod's verbs only (no database write): tools\dora.ps1 -FromFile builds it (the build's own steps grant the stats and build the items from the file's
           rows), then the launcher compares the new character's saved sheet and items with the file, row by row, and names every difference. The default is Dora on the account dora, which her runs replace each time.
           Any other name or account makes a NEW test character, which is the owner's decision (CLAUDE.md, Accounts): an agent runs such a load only on the owner's word in chat, and -Allow says that it has it.
           The name is -Name, else the file's name; a name that is taken or that ACE's name check would refuse is renamed by the rule printed by -Rule, and the old and new names are logged.

.PARAMETER Character
    save: the character's name.

.PARAMETER Out
    save: the file to write. Default cache\characters\<name>-<UTC stamp>.json under this checkout. A file inside the checkout must be one git ignores; an existing file is refused.

.PARAMETER File
    show and load: the character file.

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
    pwsh -File tools\character-file.ps1 load -File cache\characters\Qwinnie-20261218T020000Z.json
#>
[CmdletBinding()]
param(
    [Parameter(Position = 0)] [ValidateSet('save', 'show', 'load')] [string] $Action = '',
    [ValidatePattern('^([A-Za-z][A-Za-z0-9 ''-]{0,31})?$')] [string] $Character = '',
    [string] $Out = '',
    [string] $File = '',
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

function Stop-CharacterFile([string] $Why) { Write-Host "[character-file] REFUSED: $Why"; exit 1 }

if ($Rule) { Get-CharacterNameRuleText | ForEach-Object { Write-Host $_ }; exit 0 }
if (-not $Action) { Stop-CharacterFile 'give save, show or load (see Get-Help tools\character-file.ps1)' }

function Get-ReadShard {
    # The shard is read by the read-only cnf, through the backend's own helper; the backend is only read, never started or stopped.
    $runtime = Find-LifestoneServerRuntime -RepoRoot $repoRoot
    Import-Module (Join-Path (Split-Path -Parent $runtime) 'lib/LifestoneServer.psm1') -Force -DisableNameChecking
    $script:cfg = Get-LsConfig
    return { param($sql) Invoke-LsSql -Cfg $script:cfg -Cnf $script:cfg.AceCnf -Database 'ace_shard' -Sql $sql -AllowFailure -TimeoutSec 120 }
}

switch ($Action) {
    'save' {
        if (-not $Character) { Stop-CharacterFile 'save needs -Character <name>' }
        if ($File -or $Account -ne 'dora' -or $Name -or $Allow -or $Plan -or $Tag) { Stop-CharacterFile 'save takes -Character and -Out only' }
        $path = if ($Out) { if ([IO.Path]::IsPathRooted($Out)) { $Out } else { Join-Path (Get-Location).ProviderPath $Out } } else { Get-CharacterFileDefaultPath -RepoRoot $repoRoot -Name $Character }
        $path = [IO.Path]::GetFullPath($path)
        if (Test-Path -LiteralPath $path) { Stop-CharacterFile "$path exists; a save never overwrites a file (pick another -Out)" }
        # Character files are never committed: a file inside the checkout must be one git ignores.
        $inRepo = $path.StartsWith(([IO.Path]::GetFullPath($repoRoot)).TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)
        if ($inRepo) {
            & git -C $repoRoot check-ignore -q -- $path
            if ($LASTEXITCODE -ne 0) { Stop-CharacterFile "$path is inside the checkout and git does not ignore it: a character file is never committed (use cache\characters)" }
        }
        $readShard = Get-ReadShard
        Write-Host "[character-file] save: reading $Character from the shard's tables $((Get-CharacterFileTables) -join ', ') (SELECTs only)"
        try { $sheet = Read-CharacterSheet -Name $Character -Invoke $readShard } catch { Stop-CharacterFile "save ${Character}: $($_.Exception.Message)" }
        $commit = ([string](& git -C $repoRoot rev-parse HEAD)).Trim()
        $charFile = New-CharacterFile -Sheet $sheet -Commit $commit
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

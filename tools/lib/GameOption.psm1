# The launchers' -GameOption (tools\dora.ps1, tools\climb.ps1): any other game option, appended as given, and the one check that refuses a bad one by name (docs/session.md section 219, "-GameOption").

Set-StrictMode -Version Latest

function Split-GameOptionList {
    <# pwsh -File hands a list over as one word ('--a=x','--b=y' typed in PowerShell, --a=x,--b=y elsewhere): an entry starts at each --, so a comma inside a value stays. #>
    param([string[]] $GameOption = @())
    return @($GameOption | ForEach-Object { $_ -split ",(?=\s*'?--)" } | ForEach-Object { $_.Trim().Trim("'") } | Where-Object { $_ })
}

function Get-GameCatalogOptions {
    <# Every option name the game registers, read from the text of src/Lifestone.Client/Options/OptionCatalog*.cs, where each is declared new("--name", ...). #>
    param([string] $RepoRoot)
    $files = @(Get-ChildItem -LiteralPath (Join-Path $RepoRoot 'src/Lifestone.Client/Options') -Filter 'OptionCatalog*.cs' -File -ErrorAction SilentlyContinue)
    return @($files | ForEach-Object { [regex]::Matches((Get-Content -LiteralPath $_.FullName -Raw), 'new\(\s*"(--[a-z0-9]+(?:-[a-z0-9]+)*)"') } | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique)
}

function Get-GameOptionRefusal {
    <#
      Why -GameOption may not be passed, or '' when it may. Each entry is one option, --<lower-kebab-name>=<value>, with no space or double quote in the value, since the game's arguments are split at
      spaces. It may not name an option the launcher sets itself: -Own maps each to the switch that sets it, or to '' for one set by -Rule. No option twice, and each one the game registers
      (-Catalog, Get-GameCatalogOptions).
    #>
    param([string[]] $GameOption = @(), [Collections.IDictionary] $Own = @{}, [string[]] $Catalog = @(), [string] $Rule = 'the launcher''s rules')
    if ($GameOption.Count -gt 0 -and $Catalog.Count -eq 0) { return '-GameOption: no option was read from the game''s catalog (src/Lifestone.Client/Options/OptionCatalog*.cs)' }
    $seen = @{}
    foreach ($entry in $GameOption) {
        if ($entry -cnotmatch '^(--[a-z0-9]+(?:-[a-z0-9]+)*)=(.+)$') { return "-GameOption '$entry' is not one game option shaped --<name>=<value>, the name lower-case words joined by -" }
        $name = $Matches[1]
        if ($Matches[2] -match '[\s"]') { return "-GameOption '$entry': the value holds a space or a double quote, and the game's arguments are split at spaces" }
        if ($Own.Contains($name)) { return "-GameOption ${name}: the launcher sets it itself$(if ($Own[$name]) { "; give $($Own[$name])" } else { ", by $Rule" })" }
        if ($seen.ContainsKey($name)) { return "-GameOption names $name twice" }
        $seen[$name] = $true
        if ($Catalog -cnotcontains $name) { return "-GameOption $name is not an option the game registers (src/Lifestone.Client/Options/OptionCatalog*.cs)" }
    }
    return ''
}

Export-ModuleMember -Function Split-GameOptionList, Get-GameCatalogOptions, Get-GameOptionRefusal

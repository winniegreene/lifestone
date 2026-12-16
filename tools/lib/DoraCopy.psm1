# Dora as a copy of a climber (docs/session.md section 219, "A copy of a climber"; the owner, 2026-12-10): the source's sheet read from the shard as last saved, the JSON the headless build reads
# (--dora-copy), the check of her saved clones against the source's items, and her settings file written from the source's.
# The shard is read only through the caller's -Invoke (tools\dora.ps1 passes Invoke-LsSql with the read-only ace cnf); every statement here is a SELECT. Nothing here starts a process.

Set-StrictMode -Version Latest

# ACE's property ids the sheet reads (ACE.Entity/Enum/Properties @95ef426d): PropertyInt 24 AvailableSkillCredits, 25 Level; PropertyInt64 1 TotalExperience, 2 AvailableExperience.
$script:CreditsInt = 24; $script:LevelInt = 25; $script:TotalXpInt64 = 1; $script:AvailableXpInt64 = 2
# PropertyInt's augmentations and luminance augmentations, and PropertyInt64 6 AvailableLuminance and 7 MaximumLuminance (PropertyInt.cs, PropertyInt64.cs @95ef426d).
$script:AugmentationInts = @(215..246) + @(293..302) + @(309, 310) + @(326..328) + @(333..345) + @(365)
$script:LuminanceInt64s = @(6, 7)
# ACE's WeenieType of a supply line (WeenieType.cs @95ef426d): 18 Food (potions), 28 Healer (healing kits), 32 SpellComponent (tapers, scarabs, peas); 21 Container is a side pack.
# A focus is a supply line too: Generic (1) and named 'Foci of <school>' (ace_world weenie 15268 to 15271, 43173). Without the item
# school's, ACE asks the player-hash formula for Lifestone Recall (SpellFormula.FociFormula), and a copy cannot pay her escape.
$script:SupplyTypes = @(18, 28, 32); $script:ContainerType = 21
# PropertyInstanceId 2 Container, 3 Wielder; PropertyInt 10 CurrentWieldedLocation, 107 ItemCurMana; PropertyFloat 96 CheckpointTimestamp.
$script:ContainerIid = 2; $script:WielderIid = 3; $script:SlotInt = 10
# The rows of a worn item that move on their own (DoraCopy.Allowed in src/Lifestone.Client/Session/Scenarios/DoraCopy.cs): its save time and the mana it holds now.
$script:MovingRows = @('float 96', 'int 107')

function Get-DoraCopyTables {
    # The shard's tables the sheet reads, for the log and the docs.
    return @('character', 'biota', 'biota_properties_int', 'biota_properties_int64', 'biota_properties_float', 'biota_properties_bool', 'biota_properties_string', 'biota_properties_d_i_d',
        'biota_properties_i_i_d', 'biota_properties_attribute', 'biota_properties_attribute_2nd', 'biota_properties_skill', 'biota_properties_spell_book', 'biota_properties_enchantment_registry')
}

function Get-DoraCopySql {
    <#
      The SELECTs that read a character's sheet, one tagged row each (tab-separated, the tag first): char, attr, vital, skill, spell, int, int64, float, bool, string, did, iid, worn, wspell, ench, supply.
      The character is the one of that name that is not deleted nor pending deletion. Her worn items are the biotas whose Wielder is she; her supply lines the Food, Healer and SpellComponent biotas whose
      Container is she or one of her side packs, by weenie, every stack added.
    #>
    param([Parameter(Mandatory)] [ValidatePattern('^[A-Za-z][A-Za-z0-9 ''-]{0,31}$')] [string] $Name)
    $quoted = $Name -replace "'", "''"
    $me = "(SELECT c.id FROM ``character`` c WHERE c.name = '$quoted' AND c.is_Deleted = 0 AND c.delete_Time = 0)"
    $worn = "(SELECT w.object_Id FROM biota_properties_i_i_d w WHERE w.type = $script:WielderIid AND w.value = $me)"
    $packs = "(SELECT p.object_Id FROM biota_properties_i_i_d p JOIN biota pb ON pb.id = p.object_Id WHERE p.type = $script:ContainerIid AND p.value = $me AND pb.weenie_Type = $script:ContainerType)"
    $ids = "(SELECT $me UNION SELECT object_Id FROM $worn ww)"
    $sql = @(
        "SELECT 'char', c.id, c.name FROM ``character`` c WHERE c.name = '$quoted' AND c.is_Deleted = 0 AND c.delete_Time = 0;"
        "SELECT 'attr', type, init_Level, level_From_C_P, c_P_Spent FROM biota_properties_attribute WHERE object_Id = $me ORDER BY type;"
        "SELECT 'vital', type, init_Level, level_From_C_P, c_P_Spent FROM biota_properties_attribute_2nd WHERE object_Id = $me ORDER BY type;"
        "SELECT 'skill', type, s_a_c, init_Level, level_From_P_P, p_p FROM biota_properties_skill WHERE object_Id = $me ORDER BY type;"
        "SELECT 'spell', spell FROM biota_properties_spell_book WHERE object_Id = $me ORDER BY spell;"
        "SELECT 'int', object_Id, type, value FROM biota_properties_int WHERE object_Id IN $ids ORDER BY object_Id, type;"
        "SELECT 'int64', object_Id, type, value FROM biota_properties_int64 WHERE object_Id IN $ids ORDER BY object_Id, type;"
        "SELECT 'float', object_Id, type, value FROM biota_properties_float WHERE object_Id IN $worn ORDER BY object_Id, type;"
        "SELECT 'bool', object_Id, type, CAST(value AS UNSIGNED) FROM biota_properties_bool WHERE object_Id IN $worn ORDER BY object_Id, type;"
        "SELECT 'string', object_Id, type, REPLACE(REPLACE(REPLACE(value, CHAR(9), ' '), CHAR(10), ' '), CHAR(13), ' ') FROM biota_properties_string WHERE object_Id IN $worn ORDER BY object_Id, type;"
        "SELECT 'did', object_Id, type, value FROM biota_properties_d_i_d WHERE object_Id IN $worn ORDER BY object_Id, type;"
        "SELECT 'iid', object_Id, type, value FROM biota_properties_i_i_d WHERE object_Id IN $worn ORDER BY object_Id, type;"
        "SELECT 'worn', b.id, b.weenie_Class_Id, b.weenie_Type FROM biota b WHERE b.id IN $worn ORDER BY b.id;"
        "SELECT 'wspell', object_Id, spell, probability FROM biota_properties_spell_book WHERE object_Id IN $worn ORDER BY object_Id, spell;"
        "SELECT 'ench', object_Id, COUNT(*) FROM biota_properties_enchantment_registry WHERE object_Id IN $worn GROUP BY object_Id ORDER BY object_Id;"
        "SELECT 'supply', b.weenie_Class_Id, MIN(COALESCE(s.value, '')), SUM(COALESCE(n.value, 1)) FROM biota b JOIN biota_properties_i_i_d i ON i.object_Id = b.id AND i.type = $script:ContainerIid LEFT JOIN biota_properties_string s ON s.object_Id = b.id AND s.type = 1 LEFT JOIN biota_properties_int n ON n.object_Id = b.id AND n.type = 12 WHERE (i.value = $me OR i.value IN $packs) AND (b.weenie_Type IN ($($script:SupplyTypes -join ', ')) OR (b.weenie_Type = 1 AND s.value LIKE 'Foci of %')) GROUP BY b.weenie_Class_Id ORDER BY b.weenie_Class_Id;"
    )
    return ($sql -join "`n")
}

function ConvertFrom-DoraCopyRows {
    <#
      The sheet of the tagged rows Get-DoraCopySql's SELECTs print: an ordered table with name, guid, level, totalXp, availableXp, skillCredits, attributes, vitals, skills, spells, worn (each with its
      property rows by 'int 5' and its spells), supplies and augmentations (those not zero). Throws by name when the character is not found or a row is malformed.
    #>
    param([string[]] $Rows, [string] $Name = '')
    $char = $null
    $attrs = [System.Collections.Generic.List[object]]::new(); $vitals = [System.Collections.Generic.List[object]]::new(); $skills = [System.Collections.Generic.List[object]]::new()
    $spells = [System.Collections.Generic.List[uint32]]::new(); $supplies = [System.Collections.Generic.List[object]]::new()
    $props = @{}; $worn = [ordered]@{}; $itemSpells = @{}; $enchants = @{}
    foreach ($row in $Rows) {
        if (-not $row.Trim()) { continue }
        $f = $row -split "`t"
        switch ($f[0]) {
            'char' { $char = @{ Guid = [uint32]$f[1]; Name = $f[2] } }
            'attr' { $attrs.Add([ordered]@{ id = [uint32]$f[1]; init = [uint32]$f[2]; ranks = [int]$f[3]; spent = [uint32]$f[4] }) }
            'vital' { $vitals.Add([ordered]@{ id = [uint32]$f[1]; init = [uint32]$f[2]; ranks = [int]$f[3]; spent = [uint32]$f[4] }) }
            'skill' { $skills.Add([ordered]@{ id = [uint32]$f[1]; class = [uint32]$f[2]; init = [uint32]$f[3]; ranks = [int]$f[4]; spent = [uint32]$f[5] }) }
            'spell' { $spells.Add([uint32]$f[1]) }
            { $_ -in 'int', 'int64', 'float', 'bool', 'string', 'did', 'iid' } {
                $id = [uint32]$f[1]
                if (-not $props.ContainsKey($id)) { $props[$id] = [ordered]@{} }
                $props[$id]["$($f[0]) $($f[2])"] = ($f[3..($f.Count - 1)] -join "`t")
            }
            'worn' { $worn[[uint32]$f[1]] = @{ Wcid = [uint32]$f[2]; Type = [int]$f[3] } }
            'wspell' { $id = [uint32]$f[1]; if (-not $itemSpells.ContainsKey($id)) { $itemSpells[$id] = [System.Collections.Generic.List[string]]::new() }; $itemSpells[$id].Add("$($f[2]) $($f[3])") }
            'ench' { $enchants[[uint32]$f[1]] = [int]$f[2] }
            'supply' { $supplies.Add([ordered]@{ wcid = [uint32]$f[1]; name = $f[2]; count = [int]$f[3] }) }
            default { throw "copy sheet: a row of no known kind: '$row'" }
        }
    }
    if (-not $char) { throw "copy sheet: no character named '$Name' that is neither deleted nor pending deletion (table character)" }
    $mine = if ($props.ContainsKey($char.Guid)) { $props[$char.Guid] } else { @{} }
    function Get-Number($table, [string] $key) { if ($table.Contains($key)) { return [long]$table[$key] } return 0 }
    $augs = [ordered]@{}
    foreach ($id in $script:AugmentationInts) { $v = Get-Number $mine "int $id"; if ($v -ne 0) { $augs["int $id"] = $v } }
    foreach ($id in $script:LuminanceInt64s) { $v = Get-Number $mine "int64 $id"; if ($v -ne 0) { $augs["int64 $id"] = $v } }
    $items = foreach ($guid in $worn.Keys) {
        # Not $rows: that is the typed parameter $Rows (names are not case-sensitive), which would turn the table into a string.
        $itemRows = if ($props.ContainsKey($guid)) { $props[$guid] } else { [ordered]@{} }
        $slot = Get-Number $itemRows "int $script:SlotInt"
        [ordered]@{ guid = $guid; wcid = $worn[$guid].Wcid; type = $worn[$guid].Type; name = $(if ($itemRows.Contains('string 1')) { $itemRows['string 1'] } else { '' }); slot = [uint32]$slot
            enchantments = $(if ($enchants.ContainsKey($guid)) { $enchants[$guid] } else { 0 }); spells = @($(if ($itemSpells.ContainsKey($guid)) { $itemSpells[$guid] })); rows = $itemRows }
    }
    return [ordered]@{
        name = $char.Name; guid = $char.Guid; level = [int](Get-Number $mine "int $script:LevelInt"); totalXp = Get-Number $mine "int64 $script:TotalXpInt64"; availableXp = Get-Number $mine "int64 $script:AvailableXpInt64"
        skillCredits = [int](Get-Number $mine "int $script:CreditsInt"); attributes = @($attrs); vitals = @($vitals); skills = @($skills); spells = @($spells); worn = @($items); supplies = @($supplies); augmentations = $augs
    }
}

function Read-DoraCopySheet {
    <#
      Reads a character's sheet from the shard: Get-DoraCopySql through -Invoke (a scriptblock taking the SQL and returning @{ ExitCode; StdOut; StdErr }, Invoke-LsSql's shape), then
      ConvertFrom-DoraCopyRows. Throws by name when the shard cannot be read.
    #>
    param([Parameter(Mandatory)] [string] $Name, [Parameter(Mandatory)] [scriptblock] $Invoke)
    $read = & $Invoke (Get-DoraCopySql -Name $Name)
    if ($read.ExitCode -ne 0) { throw "copy sheet: the shard could not be read for $Name (exit code $($read.ExitCode)): $("$($read.StdErr)".Trim())" }
    return ConvertFrom-DoraCopyRows -Rows @("$($read.StdOut)" -split "`r?`n") -Name $Name
}

function ConvertTo-DoraCopyJson {
    # The sheet as the headless build's --dora-copy reads it (DoraCopySheet.Parse); the worn items' rows ride along for the launcher's own check.
    param([Parameter(Mandatory)] $Sheet)
    return ($Sheet | ConvertTo-Json -Depth 8)
}

function Format-DoraCopySheet {
    # The sheet in a few lines for the log: what the copy will be given.
    param([Parameter(Mandatory)] $Sheet)
    $trained = @($Sheet.skills | Where-Object { $_.class -ge 2 })
    $lines = @(
        "copy of $($Sheet.name) (0x$('{0:X8}' -f [uint32]$Sheet.guid)): level $($Sheet.level), $('{0:N0}' -f [long]$Sheet.totalXp) experience ($('{0:N0}' -f [long]$Sheet.availableXp) unspent), $($Sheet.skillCredits) skill credits"
        "  innate: $((@($Sheet.attributes) | ForEach-Object { "$($_.id)=$($_.init)+$($_.ranks)" }) -join ' ')   vitals: $((@($Sheet.vitals) | ForEach-Object { "$($_.id)+$($_.ranks)" }) -join ' ')"
        "  skills trained or specialised: $($trained.Count) ($((@($trained) | ForEach-Object { "$($_.id)$(if ($_.class -eq 3) { 's' })=$($_.ranks)" }) -join ' ')); spells: $(@($Sheet.spells).Count)"
        "  worn: $(@($Sheet.worn).Count) items: $((@($Sheet.worn) | ForEach-Object { "$($_.name) ($($_.wcid)) at 0x$('{0:X}' -f [uint32]$_.slot)$(if ($_.enchantments -gt 0) { ", $($_.enchantments) enchantments not copied" })" }) -join '; ')"
        "  supplies: $((@($Sheet.supplies) | ForEach-Object { "$($_.count) x $($_.name) ($($_.wcid))" }) -join '; ')"
        "  augmentations and luminance: $(if (@($Sheet.augmentations.Keys).Count -eq 0) { 'none' } else { (@($Sheet.augmentations.Keys) | ForEach-Object { "$_ = $($Sheet.augmentations[$_])" }) -join ', ' })"
    )
    return $lines
}

function Compare-DoraCopyItems {
    <#
      The launcher's check of her saved clones (the build's Done step has compared her sheet already): each worn item of the source is paired with hers by slot and weenie, and every property row and item spell
      is compared, an instance id that names the source standing for her guid, except the rows that move on their own ($script:MovingRows). Then the augmentations and luminance.
      Returns one line per difference; none when her saved clones are the source's.
    #>
    param([Parameter(Mandatory)] $Source, [Parameter(Mandatory)] $Her)
    $diffs = [System.Collections.Generic.List[string]]::new()
    foreach ($item in @($Source.worn)) {
        $mine = @(@($Her.worn) | Where-Object { [uint32]$_.slot -eq [uint32]$item.slot -and [uint32]$_.wcid -eq [uint32]$item.wcid }) | Select-Object -First 1
        if (-not $mine) { $diffs.Add("worn $($item.name) ($($item.wcid)) at 0x$('{0:X}' -f [uint32]$item.slot): she wears none"); continue }
        $keys = @(@($item.rows.Keys) + @($mine.rows.Keys) | Sort-Object -Unique)
        foreach ($key in $keys) {
            if ($key -in $script:MovingRows) { continue }
            $a = if ($item.rows.Contains($key)) { "$($item.rows[$key])" } else { '(none)' }
            $b = if ($mine.rows.Contains($key)) { "$($mine.rows[$key])" } else { '(none)' }
            # An instance id naming the source (its wearer, its allowed wielder) names her on her clone.
            $want = if ($key -like 'iid *' -and $a -eq "$($Source.guid)") { "$($Her.guid)" } else { $a }
            if ($want -ne $b) { $diffs.Add("worn $($item.name) ($($item.wcid)) at 0x$('{0:X}' -f [uint32]$item.slot): $key source $a$(if ($want -ne $a) { " (so $want on her)" }), Dora $b") }
        }
        $sa = (@($item.spells) | Sort-Object) -join ','; $sb = (@($mine.spells) | Sort-Object) -join ','
        if ($sa -ne $sb) { $diffs.Add("worn $($item.name) ($($item.wcid)): spells source [$sa], Dora [$sb]") }
    }
    foreach ($key in @(@($Source.augmentations.Keys) + @($Her.augmentations.Keys) | Sort-Object -Unique)) {
        $a = if ($Source.augmentations.Contains($key)) { $Source.augmentations[$key] } else { 0 }
        $b = if ($Her.augmentations.Contains($key)) { $Her.augmentations[$key] } else { 0 }
        if ($a -ne $b) { $diffs.Add("augmentation ${key}: source $a, Dora $b") }
    }
    return @($diffs)
}

function New-DoraCopySettings {
    <#
      Her settings file from the source's own Autopilot-<Name>.ini text: every line kept, but the window (pc_window, her runs' 1920x1080). A key the file lacks is added at its section's end. The buff-bot lines (Get-DoraCopyBotKeys) are kept as the source has them, each logged: she asks the bot for buffs as
      her source does (the owner, 2026-12-10). Returns @{ Text; Changes; BuffBot } with one line per change or kept bot line, and BuffBot false only when the file turns the bot off.
    #>
    param([Parameter(Mandatory)] [AllowEmptyString()] [string] $Text, [string] $Source = 'the source', [string] $Window = '1920x1080')
    $wanted = [ordered]@{
        'Display' = [ordered]@{ 'pc_window' = @($Window, 'her runs'' window') }
    }
    $lines = [System.Collections.Generic.List[string]]::new()
    foreach ($l in ($Text -split "`r?`n")) { $lines.Add($l) }
    while ($lines.Count -gt 0 -and $lines[$lines.Count - 1] -eq '') { $lines.RemoveAt($lines.Count - 1) }
    $changes = [System.Collections.Generic.List[string]]::new()
    $botOn = $true
    $section = ''
    foreach ($l in $lines) {
        if ($l -match '^\s*\[(.+)\]\s*$') { $section = $Matches[1]; continue }
        if ($l -match '^\s*([A-Za-z0-9_]+)\s*=\s*(.*?)\s*$' -and $Matches[1] -in (Get-DoraCopyBotKeys)) {
            $key = $Matches[1]; $value = ($Matches[2] -split '[;#]')[0].Trim()
            if ($key -eq 'buff_bot' -and $value -eq 'off') { $botOn = $false }
            $changes.Add("[$section] $key = $value kept (the source's buff-bot line: she asks the bot as $Source does, never his bank; the owner, 2026-12-10)")
        }
    }
    foreach ($section in $wanted.Keys) {
        $start = -1
        for ($i = 0; $i -lt $lines.Count; $i++) { if ($lines[$i].Trim() -ieq "[$section]") { $start = $i; break } }
        if ($start -lt 0) { if ($lines.Count -gt 0) { $lines.Add('') }; $lines.Add("[$section]"); $start = $lines.Count - 1 }
        foreach ($key in $wanted[$section].Keys) {
            $value = $wanted[$section][$key][0]; $why = $wanted[$section][$key][1]
            $end = $start + 1
            while ($end -lt $lines.Count -and $lines[$end] -notmatch '^\s*\[') { $end++ }
            $found = $false
            for ($i = $start + 1; $i -lt $end; $i++) {
                if ($lines[$i] -match "^\s*$([regex]::Escape($key))\s*=\s*(.*?)\s*$") {
                    $found = $true
                    $old = ($Matches[1] -split '[;#]')[0].Trim()
                    if ($old -ne $value) { $lines[$i] = "$key = $value"; $changes.Add("[$section] $key = $old -> $value ($why)") }
                    break
                }
            }
            if (-not $found) {
                $at = $end
                while ($at -gt $start + 1 -and $lines[$at - 1] -eq '') { $at-- }
                $lines.Insert($at, "$key = $value")
                $changes.Add("[$section] $key = $value added ($why)")
            }
        }
    }
    return @{ Text = (($lines -join "`n") + "`n"); Changes = @($changes); Source = $Source; BuffBot = $botOn }
}

function Get-DoraCopyBotKeys {
    # The settings keys about the buff bot a copy keeps as its source has them (AutopilotSettingsFile's BuffBotKey and TaperKeepWithBotKey, and the bot's portals' key).
    return @('buff_bot', 'taper_keep_with_bot', 'koji_portals')
}

Export-ModuleMember -Function Get-DoraCopyBotKeys, Get-DoraCopyTables, Get-DoraCopySql, ConvertFrom-DoraCopyRows, Read-DoraCopySheet, ConvertTo-DoraCopyJson, Format-DoraCopySheet, Compare-DoraCopyItems, New-DoraCopySettings

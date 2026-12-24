# The character file (docs/character-file.md; docs/session.md section 219): a character as last saved in the shard, read by SELECTs only, written as one JSON file, and checked back row by row after a load.
# The shard is read only through the caller's -Invoke (tools\character-file.ps1 and tools\dora.ps1 pass Invoke-LsSql with the read-only ace cnf); every statement here is a SELECT. Nothing here starts a process.

Set-StrictMode -Version Latest

$script:FileFormat = 'lifestone-character'
$script:FileVersion = 1

# ACE's property ids the file reads (ACE.Entity/Enum/Properties @95ef426d): PropertyInt 5 EncumbranceVal, 10 CurrentWieldedLocation, 12 StackSize, 24 AvailableSkillCredits, 25 Level, 53 PlacementPosition, 107 ItemCurMana;
# PropertyInt64 1 TotalExperience, 2 AvailableExperience; PropertyFloat 96 CheckpointTimestamp; PropertyInstanceId 1 Owner, 2 Container, 3 Wielder.
$script:CreditsInt = 24; $script:LevelInt = 25; $script:TotalXpInt64 = 1; $script:AvailableXpInt64 = 2
$script:SlotInt = 10; $script:StackInt = 12; $script:PlacementInt = 53
$script:OwnerIid = 1; $script:ContainerIid = 2; $script:WielderIid = 3
# PropertyInt's augmentations and luminance augmentations, and PropertyInt64 6 AvailableLuminance and 7 MaximumLuminance (PropertyInt.cs, PropertyInt64.cs @95ef426d).
$script:AugmentationInts = @(215..246) + @(293..302) + @(309, 310) + @(326..328) + @(333..345) + @(365)
$script:LuminanceInt64s = @(6, 7)
# ACE's WeenieType of a supply line (WeenieType.cs @95ef426d): 18 Food (potions), 28 Healer (healing kits), 32 SpellComponent (tapers, scarabs, peas); 21 Container is a side pack.
# A focus is a supply line too: Generic (1) and named 'Foci of <school>' (ace_world weenie 15268 to 15271, 43173): without the item school's, ACE asks the player-hash formula for Lifestone Recall.
$script:SupplyTypes = @(18, 28, 32); $script:ContainerType = 21
# The property kinds of a row key ('int 5'), in the order a file lists them.
$script:KindOrder = @('int', 'int64', 'float', 'bool', 'string', 'did', 'iid')

# The rows of an item the load does not send, because the pack sets them when it takes the item, with why: the server mod refuses a build that carries one (ItemBuildRules.PackSets), and the C# side's CharacterItem.NotSent
# lists the same five (a test pins that the three agree).
$script:RowsNotSent = [ordered]@{
    'iid 1'  = 'Owner: where the item is; the pack sets it'
    'iid 2'  = 'Container: where the item is; the pack sets it'
    'iid 3'  = 'Wielder: who wears it; the wear sets it'
    'int 10' = 'CurrentWieldedLocation: the slot; the wear sets it (the file keeps it as the item''s slot, and the compare reads it)'
    'int 53' = 'PlacementPosition: the item''s place in its pack; the build sets it from the item''s order (the order is compared as a sequence)'
}
# The rows the compare skips: the rows not sent but the slot (a worn item's slot is compared), and the two ACE moves on its own while an item is held or worn.
$script:RowsNotCompared = [ordered]@{
    'iid 1'    = $script:RowsNotSent['iid 1']
    'iid 2'    = $script:RowsNotSent['iid 2']
    'iid 3'    = $script:RowsNotSent['iid 3']
    'int 53'   = $script:RowsNotSent['int 53']
    'float 96' = 'CheckpointTimestamp: ACE''s save time, moved by every save'
    'int 107'  = 'ItemCurMana: the mana a worn item holds now, moved while it is worn'
}

function Get-CharacterFileRowsNotSent {
    # The row keys the load does not send, each with why.
    return $script:RowsNotSent
}

function Get-CharacterFileRowsNotCompared {
    # The row keys the compare skips, each with why.
    return $script:RowsNotCompared
}

function Get-CharacterFileTables {
    # The shard's tables the file reads, for the log and the docs.
    return @('character', 'biota', 'biota_properties_int', 'biota_properties_int64', 'biota_properties_float', 'biota_properties_bool', 'biota_properties_string', 'biota_properties_d_i_d',
        'biota_properties_i_i_d', 'biota_properties_attribute', 'biota_properties_attribute_2nd', 'biota_properties_skill', 'biota_properties_spell_book', 'biota_properties_enchantment_registry',
        'biota_properties_position', 'character_properties_quest_registry', 'character_properties_title_book')
}

function Get-CharacterFileSql {
    <#
      The SELECTs that read a character, one tagged row each (tab-separated, the tag first): char, attr, vital, skill, spell, int, int64, float, bool, string (hex of its UTF-8 bytes, so a tab, a line end or a
      backslash in a text survives the client's batch escaping), did, iid, item, ispell, ench, pos and the counts of what the file does not carry (cench, cpos, quests, titles).
      The character is the one of that name that is neither deleted nor pending deletion (ShardDatabase.IsCharacterNameAvailable, ACE.Database/ShardDatabase.cs:583-595, reads a name the same way). Her items are every
      biota whose Wielder is she (worn or wielded), whose Container is she (her main pack) or whose Container is one of her side packs (a Container weenie type), and nothing deeper.
    #>
    param([Parameter(Mandatory)] [ValidatePattern('^[A-Za-z][A-Za-z0-9 ''-]{0,31}$')] [string] $Name)
    $quoted = $Name -replace "'", "''"
    $me = "(SELECT c.id FROM ``character`` c WHERE c.name = '$quoted' AND c.is_Deleted = 0 AND c.delete_Time = 0)"
    $worn = "SELECT w.object_Id FROM biota_properties_i_i_d w WHERE w.type = $script:WielderIid AND w.value = $me"
    $main = "SELECT m.object_Id FROM biota_properties_i_i_d m WHERE m.type = $script:ContainerIid AND m.value = $me"
    $packs = "SELECT p.object_Id FROM biota_properties_i_i_d p JOIN biota pb ON pb.id = p.object_Id WHERE p.type = $script:ContainerIid AND p.value = $me AND pb.weenie_Type = $script:ContainerType"
    $inPacks = "SELECT i.object_Id FROM biota_properties_i_i_d i WHERE i.type = $script:ContainerIid AND i.value IN ($packs)"
    $items = "($worn UNION $main UNION $inPacks)"
    $all = "(SELECT $me UNION $worn UNION $main UNION $inPacks)"
    $sql = @(
        "SELECT 'char', c.id, c.name FROM ``character`` c WHERE c.name = '$quoted' AND c.is_Deleted = 0 AND c.delete_Time = 0;"
        "SELECT 'attr', type, init_Level, level_From_C_P, c_P_Spent FROM biota_properties_attribute WHERE object_Id = $me ORDER BY type;"
        "SELECT 'vital', type, init_Level, level_From_C_P, c_P_Spent FROM biota_properties_attribute_2nd WHERE object_Id = $me ORDER BY type;"
        "SELECT 'skill', type, s_a_c, init_Level, level_From_P_P, p_p FROM biota_properties_skill WHERE object_Id = $me ORDER BY type;"
        "SELECT 'spell', spell FROM biota_properties_spell_book WHERE object_Id = $me ORDER BY spell;"
        "SELECT 'int', object_Id, type, value FROM biota_properties_int WHERE object_Id IN $all ORDER BY object_Id, type;"
        "SELECT 'int64', object_Id, type, value FROM biota_properties_int64 WHERE object_Id IN $all ORDER BY object_Id, type;"
        "SELECT 'float', object_Id, type, value FROM biota_properties_float WHERE object_Id IN $items ORDER BY object_Id, type;"
        "SELECT 'bool', object_Id, type, CAST(value AS UNSIGNED) FROM biota_properties_bool WHERE object_Id IN $items ORDER BY object_Id, type;"
        "SELECT 'string', object_Id, type, HEX(value) FROM biota_properties_string WHERE object_Id IN $items ORDER BY object_Id, type;"
        "SELECT 'did', object_Id, type, value FROM biota_properties_d_i_d WHERE object_Id IN $items ORDER BY object_Id, type;"
        "SELECT 'iid', object_Id, type, value FROM biota_properties_i_i_d WHERE object_Id IN $items ORDER BY object_Id, type;"
        "SELECT 'item', b.id, b.weenie_Class_Id, b.weenie_Type, IF(b.id IN ($worn), 'worn', IF(b.id IN ($main), 'main', 'pack')), COALESCE((SELECT k.value FROM biota_properties_i_i_d k WHERE k.object_Id = b.id AND k.type = $script:ContainerIid), 0) FROM biota b WHERE b.id IN $items ORDER BY b.id;"
        "SELECT 'ispell', object_Id, spell, probability FROM biota_properties_spell_book WHERE object_Id IN $items ORDER BY object_Id, spell;"
        "SELECT 'ench', object_Id, COUNT(*) FROM biota_properties_enchantment_registry WHERE object_Id IN $items GROUP BY object_Id ORDER BY object_Id;"
        "SELECT 'pos', object_Id, COUNT(*) FROM biota_properties_position WHERE object_Id IN $items GROUP BY object_Id ORDER BY object_Id;"
        "SELECT 'cench', COUNT(*) FROM biota_properties_enchantment_registry WHERE object_Id = $me;"
        "SELECT 'cpos', COUNT(*) FROM biota_properties_position WHERE object_Id = $me;"
        "SELECT 'quests', COUNT(*) FROM character_properties_quest_registry WHERE character_Id = $me;"
        "SELECT 'titles', COUNT(*) FROM character_properties_title_book WHERE character_Id = $me;"
    )
    return ($sql -join "`n")
}

function ConvertFrom-CharacterFileRows {
    <#
      The sheet of the tagged rows Get-CharacterFileSql's SELECTs print: an ordered table with name, guid, level, totalXp, availableXp, skillCredits, attributes, vitals, skills, spells, augmentations (those not zero),
      items (every worn item, main-pack item and side-pack item, each with its place, its order, its rows by 'int 5' and its spells), supplies (derived from the items) and counts (what the file does not carry).
      An item's order is its index among its container's items of its own kind (packs and other items keep their own order, as ACE's PlacementPosition does, Container.cs:564-570), by PlacementPosition then guid.
      The items are listed in the order a load builds them: main-pack items and side packs in order, then each side pack's items, then what is worn. Throws by name when the character is not found or a row is malformed.
    #>
    param([string[]] $Rows, [string] $Name = '')
    $char = $null
    $attrs = [System.Collections.Generic.List[object]]::new(); $vitals = [System.Collections.Generic.List[object]]::new(); $skills = [System.Collections.Generic.List[object]]::new()
    $spells = [System.Collections.Generic.List[uint32]]::new()
    $props = @{}; $itemRows = [ordered]@{}; $itemSpells = @{}; $enchants = @{}; $positions = @{}
    $counts = @{ cench = 0; cpos = 0; quests = 0; titles = 0 }
    foreach ($row in $Rows) {
        if (-not $row.Trim()) { continue }
        $f = $row -split "`t"
        switch ($f[0]) {
            'char' { $char = @{ Guid = [uint32]$f[1]; Name = $f[2] } }
            'attr' { $attrs.Add([ordered]@{ id = [uint32]$f[1]; init = [uint32]$f[2]; ranks = [int]$f[3]; spent = [uint32]$f[4] }) }
            'vital' { $vitals.Add([ordered]@{ id = [uint32]$f[1]; init = [uint32]$f[2]; ranks = [int]$f[3]; spent = [uint32]$f[4] }) }
            'skill' { $skills.Add([ordered]@{ id = [uint32]$f[1]; class = [uint32]$f[2]; init = [uint32]$f[3]; ranks = [int]$f[4]; spent = [uint32]$f[5] }) }
            'spell' { $spells.Add([uint32]$f[1]) }
            { $_ -in $script:KindOrder } {
                $id = [uint32]$f[1]
                if (-not $props.ContainsKey($id)) { $props[$id] = @{} }
                $value = if ($f[0] -eq 'string') { Convert-CharacterFileHexText $f[3] } else { ($f[3..($f.Count - 1)] -join "`t") }
                $props[$id]["$($f[0]) $($f[2])"] = $value
            }
            'item' { $itemRows[[uint32]$f[1]] = @{ Wcid = [uint32]$f[2]; Type = [int]$f[3]; Where = $f[4]; Container = [uint32]$f[5] } }
            'ispell' { $id = [uint32]$f[1]; if (-not $itemSpells.ContainsKey($id)) { $itemSpells[$id] = [System.Collections.Generic.List[string]]::new() }; $itemSpells[$id].Add("$($f[2]) $($f[3])") }
            'ench' { $enchants[[uint32]$f[1]] = [int]$f[2] }
            'pos' { $positions[[uint32]$f[1]] = [int]$f[2] }
            { $_ -in 'cench', 'cpos', 'quests', 'titles' } { $counts[$f[0]] = [int]$f[1] }
            default { throw "character file: a row of no known kind: '$row'" }
        }
    }
    if (-not $char) { throw "character file: no character named '$Name' that is neither deleted nor pending deletion (table character)" }
    $mine = if ($props.ContainsKey($char.Guid)) { $props[$char.Guid] } else { @{} }
    function Get-Number($table, [string] $key) { if ($table.Contains($key)) { return [long]$table[$key] } return 0 }
    $augs = [ordered]@{}
    foreach ($id in $script:AugmentationInts) { $v = Get-Number $mine "int $id"; if ($v -ne 0) { $augs["int $id"] = $v } }
    foreach ($id in $script:LuminanceInt64s) { $v = Get-Number $mine "int64 $id"; if ($v -ne 0) { $augs["int64 $id"] = $v } }
    $items = [System.Collections.Generic.List[object]]::new()
    foreach ($guid in $itemRows.Keys) {
        $r = if ($props.ContainsKey($guid)) { $props[$guid] } else { @{} }
        # Not $rows: that is the typed parameter $Rows (names are not case-sensitive), which would turn the table into a string.
        $itemProps = [ordered]@{}
        foreach ($kind in $script:KindOrder) {
            foreach ($key in @($r.Keys | Where-Object { $_.StartsWith("$kind ") } | Sort-Object { [uint32]($_.Substring($kind.Length + 1)) })) { $itemProps[$key] = $r[$key] }
        }
        $where = $itemRows[$guid].Where
        $isPack = $itemRows[$guid].Type -eq $script:ContainerType
        $items.Add([ordered]@{
                guid = $guid; wcid = $itemRows[$guid].Wcid; type = $itemRows[$guid].Type; name = $(if ($itemProps.Contains('string 1')) { $itemProps['string 1'] } else { '' })
                where = $where; container = $(if ($where -eq 'worn') { [uint32]0 } else { $itemRows[$guid].Container }); slot = [uint32](Get-Number $r "int $script:SlotInt"); pack = $isPack; order = 0
                enchantments = $(if ($enchants.ContainsKey($guid)) { $enchants[$guid] } else { 0 }); positions = $(if ($positions.ContainsKey($guid)) { $positions[$guid] } else { 0 })
                spells = @($(if ($itemSpells.ContainsKey($guid)) { $itemSpells[$guid] })); rows = $itemProps
            })
    }
    # Each container's items of one kind, in ACE's order (PlacementPosition, then guid): the order is the index in that list.
    foreach ($group in ($items | Where-Object { $_.where -ne 'worn' } | Group-Object { "$($_.container)/$($_.pack)" })) {
        $i = 0
        foreach ($item in @($group.Group | Sort-Object { [long](Get-Number $_.rows "int $script:PlacementInt") }, { $_.guid })) { $item.order = $i++ }
    }
    # The load's order: the main pack's items then its side packs (each in order), then each side pack's contents, then what is worn.
    $ordered = [System.Collections.Generic.List[object]]::new()
    $inMain = @($items | Where-Object { $_.where -eq 'main' } | Sort-Object { [int]$_.pack }, { $_.order })
    foreach ($item in $inMain) { $ordered.Add($item) }
    foreach ($pack in @($inMain | Where-Object { $_.pack })) { foreach ($item in @($items | Where-Object { $_.where -eq 'pack' -and $_.container -eq $pack.guid } | Sort-Object { [int]$_.pack }, { $_.order })) { $ordered.Add($item) } }
    foreach ($item in @($items | Where-Object { $_.where -eq 'pack' -and $_.container -notin @($inMain | Where-Object { $_.pack } | ForEach-Object { $_.guid }) })) { $ordered.Add($item) }
    foreach ($item in @($items | Where-Object { $_.where -eq 'worn' } | Sort-Object { $_.slot }, { $_.guid })) { $ordered.Add($item) }
    return [ordered]@{
        name = $char.Name; guid = $char.Guid; level = [int](Get-Number $mine "int $script:LevelInt"); totalXp = Get-Number $mine "int64 $script:TotalXpInt64"; availableXp = Get-Number $mine "int64 $script:AvailableXpInt64"
        skillCredits = [int](Get-Number $mine "int $script:CreditsInt"); attributes = @($attrs); vitals = @($vitals); skills = @($skills); spells = @($spells); augmentations = $augs
        items = @($ordered); supplies = @(Get-CharacterFileSupplies -Items $ordered); counts = $counts
    }
}

function Convert-CharacterFileHexText {
    # A text the SELECTs print as HEX: its bytes are UTF-8 (the column is utf8mb4).
    param([string] $Hex)
    if (-not $Hex) { return '' }
    if ($Hex.Length % 2 -ne 0 -or $Hex -notmatch '^[0-9A-Fa-f]+$') { throw "character file: a text row is not hexadecimal: '$Hex'" }
    $bytes = [byte[]]::new($Hex.Length / 2)
    for ($i = 0; $i -lt $bytes.Length; $i++) { $bytes[$i] = [Convert]::ToByte($Hex.Substring(2 * $i, 2), 16) }
    return [Text.Encoding]::UTF8.GetString($bytes)
}

function Read-CharacterSheet {
    <#
      Reads a character's sheet from the shard: Get-CharacterFileSql through -Invoke (a scriptblock taking the SQL and returning @{ ExitCode; StdOut; StdErr }, Invoke-LsSql's shape), then
      ConvertFrom-CharacterFileRows. Throws by name when the shard cannot be read.
    #>
    param([Parameter(Mandatory)] [string] $Name, [Parameter(Mandatory)] [scriptblock] $Invoke)
    $read = & $Invoke (Get-CharacterFileSql -Name $Name)
    if ($read.ExitCode -ne 0) { throw "character file: the shard could not be read for $Name (exit code $($read.ExitCode)): $("$($read.StdErr)".Trim())" }
    return ConvertFrom-CharacterFileRows -Rows @("$($read.StdOut)" -split "`r?`n") -Name $Name
}

function Get-CharacterFileNotCarried {
    <#
      What the file leaves out, one entry per field with why, and with how much the source holds of it (so the file says what it did not take). Loading can set only what the mod's verbs set (docs/session.md
      section 219, "A copy of a climber"): xp, skill training and raises through the game's own actions, spells and items (item build). The account and its password are never in the file.
    #>
    param([Parameter(Mandatory)] $Sheet)
    $c = $Sheet.counts
    $itemEnchants = 0; $itemPositions = 0
    foreach ($i in @($Sheet.items)) { $itemEnchants += [int]$i.enchantments; $itemPositions += [int]$i.positions }
    $skipped = ($script:RowsNotSent.Keys | ForEach-Object { "$_ ($($script:RowsNotSent[$_]))" }) -join '; '
    $moving = ($script:RowsNotCompared.Keys | Where-Object { -not $script:RowsNotSent.Contains($_) } | ForEach-Object { "$_ ($($script:RowsNotCompared[$_]))" }) -join '; '
    return @(
        [ordered]@{ field = 'account'; why = 'the account and its password are never written (the account is the loader''s choice; secrets stay in server\runtime\secrets.json)' }
        [ordered]@{ field = 'character guid, name and position'; why = 'the loaded character is a new one: ACE gives it a guid, the loader names it, and the build places and binds it' }
        [ordered]@{ field = 'character enchantments'; why = "no verb sets one, and each runs on its own clock; the source holds $($c.cench) (her buff pass casts her own)" }
        [ordered]@{ field = 'item enchantments'; why = "buffs cast on items run on their own clock; the source's items hold $itemEnchants" }
        [ordered]@{ field = 'item positions'; why = "a position row is where an item stands in the world; the source's items hold $itemPositions" }
        [ordered]@{ field = 'character positions (bind, recall ties)'; why = "the build binds the new character at its home town's lifestone; the source holds $($c.cpos) position rows" }
        [ordered]@{ field = 'quest flags'; why = "the mod's quest stamp adds a completion at the current time and cannot set a registry row's count or time; the source holds $($c.quests)" }
        [ordered]@{ field = 'titles'; why = "no verb sets a title; the source holds $($c.titles)" }
        [ordered]@{ field = 'house ownership, allegiance, fellowship, friends, squelches, shortcuts, options, contracts'; why = 'none is part of a character''s sheet or items, and no verb sets any' }
        [ordered]@{ field = 'item rows the load leaves out'; why = "the file keeps them; the load does not send them: $skipped; and the compare skips the rows ACE moves on its own: $moving" }
        [ordered]@{ field = 'item palettes, textures, animation parts, emotes, generators, create lists'; why = 'tables an item takes from its weenie; a rebuilt item gets its weenie''s' }
        [ordered]@{ field = 'augmentations and luminance beyond the heritage''s innate'; why = "kept in the file's sheet ($(@($Sheet.augmentations.Keys).Count) held); no verb grants one, so a file that holds any is refused by the load" }
    )
}

function New-CharacterFile {
    <#
      The file's object for a sheet: format, version, the UTC time of the save, the source (its name, guid, level and the repository commit that wrote the file), the list of what is not carried, the sheet and the items.
      The load's own block (the name asked, the order of creation) is not here: the load adds it to its run's copy of the file, and the file itself is never changed.
    #>
    param([Parameter(Mandatory)] $Sheet, [string] $Commit = '', [datetime] $Saved = [datetime]::UtcNow)
    $items = @($Sheet.items)
    $sheetOnly = [ordered]@{
        level = $Sheet.level; totalXp = $Sheet.totalXp; availableXp = $Sheet.availableXp; skillCredits = $Sheet.skillCredits
        attributes = @($Sheet.attributes); vitals = @($Sheet.vitals); skills = @($Sheet.skills); spells = @($Sheet.spells); augmentations = $Sheet.augmentations
    }
    return [ordered]@{
        format = $script:FileFormat; version = $script:FileVersion; saved = $Saved.ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ')
        source = [ordered]@{ name = $Sheet.name; guid = $Sheet.guid; level = $Sheet.level; commit = $Commit }
        notCarried = @(Get-CharacterFileNotCarried -Sheet $Sheet)
        sheet = $sheetOnly
        items = $items
    }
}

function ConvertTo-CharacterFileJson {
    param([Parameter(Mandatory)] $File)
    return ($File | ConvertTo-Json -Depth 8)
}

function ConvertFrom-LiveCharacterSnapshot {
    <# Translate the saved live-character rows into the same tagged rows as Get-CharacterFileSql. No server access. #>
    param([Parameter(Mandatory)] [System.Collections.IDictionary] $Snapshot)
    function Require-Fields($Object, [string[]] $Fields, [string] $Context) {
        if ($Object -isnot [System.Collections.IDictionary]) { throw "snapshot: $Context is not a row" }
        foreach ($field in $Fields) { if (-not $Object.Contains($field) -or $null -eq $Object[$field]) { throw "snapshot: $Context has no $field" } }
    }
    function Get-RowSet($Object, [string] $Key) {
        if (-not $Object.Contains($Key) -or $Object[$Key] -isnot [array]) { throw "snapshot: missing or invalid $Key" }
        return ,$Object[$Key]
    }
    function Get-RowProperty($Object, [string] $Kind, [uint32] $Type) {
        $found = @((Get-RowSet $Object "biota_properties_$Kind") | Where-Object { $_['type'] -eq $Type })
        if ($found.Count -gt 1) { throw "snapshot: duplicate $Kind $Type" }
        if ($found.Count) { Require-Fields $found[0] @('value') $Kind; return $found[0]['value'] }
        return 0
    }
    Require-Fields $Snapshot @('format','utc','character','level','xp','player_row','character_row','inventory','wielded') 'root'
    if ($Snapshot['format'] -ne 'lifestone-live-character-v1') { throw 'snapshot: unsupported format' }
    $player = $Snapshot['player_row']; $character = $Snapshot['character_row']
    Require-Fields $player @('id','weenie_class_id','weenie_type') 'player'
    Require-Fields $character @('id','name','is_deleted','delete_time') 'character'
    $id = [uint32]$player['id']
    if (-not $id -or $id -ne [uint32]$character['id'] -or $character['name'] -cne $Snapshot['character'] -or $character['is_deleted'] -or $character['delete_time']) { throw 'snapshot: character identity or deletion state does not match' }
    if ($Snapshot['character'] -notmatch '^[A-Za-z][A-Za-z0-9 ''-]{0,31}$') { throw 'snapshot: invalid character name' }
    if ((Get-RowProperty $player 'int' $script:LevelInt) -ne $Snapshot['level'] -or (Get-RowProperty $player 'int64' $script:TotalXpInt64) -ne $Snapshot['xp']) { throw 'snapshot: level or experience disagrees with player rows' }
    $lines = [System.Collections.Generic.List[string]]::new()
    function Add-TaggedRow([object[]] $Fields) {
        $line = ($Fields | ForEach-Object { if ($_ -is [IFormattable]) { $_.ToString($null, [Globalization.CultureInfo]::InvariantCulture) } else { [string]$_ } }) -join "`t"
        if ($line -match '[\r\n]') { throw 'snapshot: invalid row text' }
        $lines.Add($line)
    }
    Add-TaggedRow @('char', $id, $Snapshot['character'])
    foreach ($spec in @(@('attribute','attr'), @('attribute2nd','vital'), @('skill','skill'))) {
        foreach ($r in @((Get-RowSet $player "biota_properties_$($spec[0])") | Sort-Object { $_['type'] })) {
            if ($spec[1] -eq 'skill') {
                Require-Fields $r @('type','sac','init_level','level_from_pp','pp') 'skill'
                Add-TaggedRow @('skill',$r['type'],$r['sac'],$r['init_level'],$r['level_from_pp'],$r['pp'])
            } else {
                Require-Fields $r @('type','init_level','level_from_cp','cp_spent') $spec[0]
                Add-TaggedRow @($spec[1],$r['type'],$r['init_level'],$r['level_from_cp'],$r['cp_spent'])
            }
        }
    }
    foreach ($r in @((Get-RowSet $player 'biota_properties_spell_book') | Sort-Object { $_['spell'] })) {
        Require-Fields $r @('spell') 'spell'; Add-TaggedRow @('spell',$r['spell'])
    }
    Add-TaggedRow @('cench', (Get-RowSet $player 'biota_properties_enchantment_registry').Count)
    Add-TaggedRow @('cpos', (Get-RowSet $player 'biota_properties_position').Count)
    Add-TaggedRow @('quests', (Get-RowSet $character 'character_properties_quest_registry').Count)
    Add-TaggedRow @('titles', (Get-RowSet $character 'character_properties_title_book').Count)
    $inventory = Get-RowSet $Snapshot 'inventory'; $wielded = Get-RowSet $Snapshot 'wielded'
    $seen = @{}; $worn = @{}; $packs = @{}
    foreach ($q in $wielded) { Require-Fields $q @('id') 'wielded item'; $worn[[uint32]$q['id']] = $true }
    foreach ($q in $inventory) {
        Require-Fields $q @('id','weenie_type') 'inventory item'
        if ($q['weenie_type'] -eq $script:ContainerType -and (Get-RowProperty $q 'iid' $script:ContainerIid) -eq $id) { $packs[[uint32]$q['id']] = $true }
    }
    foreach ($q in @($player) + @(@($inventory) + @($wielded) | Sort-Object { $_['id'] })) {
        Require-Fields $q @('id','weenie_class_id','weenie_type') 'biota'
        $gid = [uint32]$q['id']
        if (-not $gid -or $seen.ContainsKey($gid)) { throw 'snapshot: duplicate or invalid biota id' }; $seen[$gid] = $true
        if ($gid -ne $id) {
            $owner = [uint32](Get-RowProperty $q 'iid' $script:ContainerIid)
            $where = if ($worn.ContainsKey($gid)) {
                if ((Get-RowProperty $q 'iid' $script:WielderIid) -ne $id) { throw 'snapshot: worn item has another wielder' }; 'worn'
            } elseif ($owner -eq $id) { 'main' } elseif ($packs.ContainsKey($owner)) { 'pack' } else { throw 'snapshot: item is outside the character inventory' }
            Add-TaggedRow @('item',$gid,$q['weenie_class_id'],$q['weenie_type'],$where,$owner)
            foreach ($r in @((Get-RowSet $q 'biota_properties_spell_book') | Sort-Object { $_['spell'] })) {
                Require-Fields $r @('spell','probability') 'item spell'; Add-TaggedRow @('ispell',$gid,$r['spell'],$r['probability'])
            }
            Add-TaggedRow @('ench',$gid,(Get-RowSet $q 'biota_properties_enchantment_registry').Count)
            Add-TaggedRow @('pos',$gid,(Get-RowSet $q 'biota_properties_position').Count)
        }
        $kinds = if ($gid -eq $id) { @('int','int64') } else { $script:KindOrder }
        foreach ($kind in $kinds) {
            foreach ($r in @((Get-RowSet $q "biota_properties_$kind") | Sort-Object { $_['type'] })) {
                Require-Fields $r @('type','value') $kind
                $value = $r['value']
                if ($kind -eq 'string') { $value = [Convert]::ToHexString([Text.Encoding]::UTF8.GetBytes([string]$value)) }
                if ($kind -eq 'bool') { $value = [int][bool]$value }
                Add-TaggedRow @($kind,$gid,$r['type'],$value)
            }
        }
    }
    $sheet = ConvertFrom-CharacterFileRows -Rows $lines.ToArray() -Name $Snapshot['character']
    try { $saved = if ($Snapshot['utc'] -is [datetime]) { $Snapshot['utc'] } else { [datetime]::Parse([string]$Snapshot['utc'], [Globalization.CultureInfo]::InvariantCulture, [Globalization.DateTimeStyles]::RoundtripKind) } } catch { throw 'snapshot: invalid UTC timestamp' }
    return New-CharacterFile -Sheet $sheet -Saved $saved
}

function Get-CharacterFileDefaultPath {
    # cache\characters\<name>-<UTC stamp>.json under the checkout (cache\ is gitignored: a character file is never committed).
    param([Parameter(Mandatory)] [string] $RepoRoot, [Parameter(Mandatory)] [string] $Name, [datetime] $Now = [datetime]::UtcNow)
    $safe = ($Name -replace '[^A-Za-z0-9]+', '-').Trim('-')
    return Join-Path $RepoRoot (Join-Path 'cache/characters' "$safe-$($Now.ToUniversalTime().ToString('yyyyMMddTHHmmssZ')).json")
}

function Read-CharacterFile {
    <#
      A character file's object from its path, checked: the format name, a version this module knows, and the parts a load reads. Throws by name.
    #>
    param([Parameter(Mandatory)] [string] $Path)
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { throw "character file: no file $Path" }
    try { $file = Get-Content -LiteralPath $Path -Raw -Encoding utf8 | ConvertFrom-Json -AsHashtable -Depth 32 } catch { throw "character file: $Path is not JSON: $($_.Exception.Message)" }
    if ($file -is [System.Collections.IDictionary] -and $file['format'] -eq 'lifestone-live-character-v1') { return ConvertFrom-LiveCharacterSnapshot -Snapshot $file }
    if ($file -isnot [System.Collections.IDictionary] -or $file['format'] -ne $script:FileFormat) { throw "character file: $Path is not a $script:FileFormat file" }
    if ($file['version'] -ne $script:FileVersion) { throw "character file: $Path is version $($file['version']); this tool reads version $script:FileVersion" }
    foreach ($part in 'saved', 'source', 'notCarried', 'sheet', 'items') { if (-not $file.ContainsKey($part)) { throw "character file: $Path has no '$part'" } }
    # ConvertFrom-Json turns an ISO time into a DateTime: the file's text is UTC, as it was written.
    if ($file['saved'] -is [datetime]) { $file['saved'] = $file['saved'].ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ') }
    return $file
}

function Format-CharacterFileSummary {
    # The file in a few lines, for the log and for what a save shows.
    param([Parameter(Mandatory)] $File)
    $s = $File['sheet']; $items = @($File['items'])
    $trained = @($s['skills'] | Where-Object { $_['class'] -ge 2 })
    $by = @($items | Group-Object { $_['where'] } | Sort-Object Name | ForEach-Object { "$($_.Count) $($_.Name)" }) -join ', '
    $packs = @($items | Where-Object { $_['pack'] })
    $rowCount = 0; foreach ($i in $items) { $rowCount += @($i['rows'].Keys).Count + @($i['spells']).Count }
    $lines = @(
        "character file: $($File['source']['name']) (0x$('{0:X8}' -f [uint32]$File['source']['guid'])) saved $($File['saved']) at commit $($File['source']['commit']): level $($s['level']), $('{0:N0}' -f [long]$s['totalXp']) experience ($('{0:N0}' -f [long]$s['availableXp']) unspent), $($s['skillCredits']) skill credits"
        "  innate: $((@($s['attributes']) | ForEach-Object { "$($_['id'])=$($_['init'])+$($_['ranks'])" }) -join ' ')   vitals: $((@($s['vitals']) | ForEach-Object { "$($_['id'])+$($_['ranks'])" }) -join ' ')"
        "  skills trained or specialised: $($trained.Count) ($((@($trained) | ForEach-Object { "$($_['id'])$(if ($_['class'] -eq 3) { 's' })=$($_['ranks'])" }) -join ' ')); spells: $(@($s['spells']).Count)"
        "  items: $($items.Count) ($by; $($packs.Count) side pack(s)), $rowCount property rows and item spells"
        "  worn: $((@($items | Where-Object { $_['where'] -eq 'worn' }) | ForEach-Object { "$($_['name']) ($($_['wcid'])) at 0x$('{0:X}' -f [uint32]$_['slot'])" }) -join '; ')"
        "  augmentations and luminance: $(if (@($s['augmentations'].Keys).Count -eq 0) { 'none' } else { (@($s['augmentations'].Keys) | ForEach-Object { "$_ = $($s['augmentations'][$_])" }) -join ', ' })"
        "  not carried: $((@($File['notCarried']) | ForEach-Object { $_['field'] }) -join '; ')"
    )
    if ($File['grown']) {
        $g = $File['grown']; $put = @($g['items'] | Where-Object { $_ }); $learned = @($g['learned'] | Where-Object { $_ })
        $lines += "  $($g['text']); $($learned.Count) spell(s) learned by its plan$(if ($put.Count) { "; $($put -join '; ')" })"
    }
    return $lines
}

function Get-CharacterFileWorldSql {
    <#
      The SELECTs over the world database that read items as the world has them, in the tagged rows of Get-CharacterFileSql: each weenie stands as a worn item whose guid is its weenie id. ConvertFrom-CharacterFileRows reads them.
    #>
    param([Parameter(Mandatory)] [uint32[]] $Wcid)
    $ids = '(' + ((@($Wcid) | Sort-Object -Unique) -join ', ') + ')'
    $sql = @("SELECT 'char', 0, 'the world';", "SELECT 'item', class_Id, class_Id, type, 'worn', 0 FROM weenie WHERE class_Id IN $ids ORDER BY class_Id;")
    $values = [ordered]@{ int = 'value'; int64 = 'value'; float = 'value'; bool = 'CAST(value AS UNSIGNED)'; string = 'HEX(value)'; d_i_d = 'value'; i_i_d = 'value' }
    foreach ($kind in $values.Keys) { $sql += "SELECT '$($kind -replace '_')', object_Id, type, $($values[$kind]) FROM weenie_properties_$kind WHERE object_Id IN $ids ORDER BY object_Id, type;" }
    $sql += "SELECT 'ispell', object_Id, spell, probability FROM weenie_properties_spell_book WHERE object_Id IN $ids ORDER BY object_Id, spell;"
    return ($sql -join "`n")
}

# The slots of one hand (EquipMask, ACE.Entity/Enum/EquipMask.cs): a melee weapon, a missile weapon, a held caster and a two-handed weapon; the last also takes the shield's.
$script:MainHand = 0x100000 -bor 0x400000 -bor 0x1000000 -bor 0x2000000
$script:TwoHanded = 0x2000000
$script:ShieldSlot = 0x200000

function Add-CharacterFileItem {
    <#
      Puts an item of the world into a character file, worn at -Slot: -Item is a weenie as ConvertFrom-CharacterFileRows read it from Get-CharacterFileWorldSql. It is marked world = true, for the compare after a load
      (Compare-CharacterFileItems). What the character wears there, or holds in the same hand, goes to the end of its main pack. Throws by name for an item that is worn elsewhere or needs a higher level.
      Returns one line for each item put on or moved.
    #>
    param([Parameter(Mandatory)] $File, [Parameter(Mandatory)] $Item, [Parameter(Mandatory)] [uint32] $Slot, [int] $Level = 0)
    $label = "$($Item['name']) ($($Item['wcid']))"
    $valid = [uint32]$(if ($Item['rows'].Contains('int 9')) { $Item['rows']['int 9'] } else { 0 })
    if ($Slot -eq 0 -or ($valid -band $Slot) -ne $Slot) { throw "$label is not worn at 0x$('{0:X}' -f $Slot): the world has it worn at 0x$('{0:X}' -f $valid)" }
    $lines = [System.Collections.Generic.List[string]]::new()
    $need = if ($Item['rows'].Contains('int 158')) { [int]$Item['rows']['int 158'] } else { 0 }
    if ($need -eq 7) { # WieldRequirement.Level (ACE.Entity/Enum/WieldRequirement.cs), its level in WieldDifficulty
        if ($Level -gt 0 -and [int]$Item['rows']['int 160'] -gt $Level) { throw "$label needs level $($Item['rows']['int 160']), and the file is of level $Level" }
    }
    elseif ($need -ne 0) { $lines.Add("TODO(dora-grow-wield): $label has a wield requirement of kind $need that is not checked here; the load's own wear step refuses it by name when it is not met") }
    $source = [uint32]$File['source']['guid']
    $items = @($File['items'])
    $hand = [uint32]$(if ($Slot -band $script:MainHand) { $script:MainHand } else { 0 }) -bor $(if ($Slot -eq $script:TwoHanded) { $script:ShieldSlot } else { 0 })
    $main = @($items | Where-Object { $_['where'] -eq 'main' -and -not $_['pack'] })
    $order = 1 + [int](@($main | ForEach-Object { [int]$_['order'] }) + -1 | Measure-Object -Maximum).Maximum
    $place = [Math]::Max($order, 1 + [int](@($main | Where-Object { $_['rows'].Contains('int 53') } | ForEach-Object { [int]$_['rows']['int 53'] }) + -1 | Measure-Object -Maximum).Maximum)
    foreach ($worn in @($items | Where-Object { $_['where'] -eq 'worn' })) {
        $at = [uint32]$worn['slot']
        if (-not ($at -band $Slot) -and -not ($at -band $hand) -and -not ($at -eq $script:TwoHanded -and $Slot -eq $script:ShieldSlot)) { continue }
        $worn['where'] = 'main'; $worn['container'] = $source; $worn['slot'] = [uint32]0; $worn['order'] = $order++
        # Its rows as ACE keeps them on an item that lies in a pack: no slot, no wielder and no place on the body (ParentLocation), and Placement at rest.
        foreach ($row in 'int 10', 'int 52', 'iid 3') { $worn['rows'].Remove($row) }
        $worn['rows']['iid 2'] = "$source"; $worn['rows']['int 53'] = "$place"; $place++
        if ($worn['rows'].Contains('int 65')) { $worn['rows']['int 65'] = '101' }
        $lines.Add("$($worn['name']) ($($worn['wcid'])) at 0x$('{0:X}' -f $at) goes to the main pack")
    }
    $new = $Item | ConvertTo-Json -Depth 8 | ConvertFrom-Json -AsHashtable
    $new['guid'] = [uint32](1 + (@($items | ForEach-Object { [uint32]$_['guid'] }) + 0 | Measure-Object -Maximum).Maximum)
    $new['where'] = 'worn'; $new['container'] = [uint32]0; $new['slot'] = $Slot; $new['world'] = $true
    $new['rows']['int 10'] = "$Slot"
    # The load's order (ConvertFrom-CharacterFileRows): the main pack's items, its side packs, what they hold, then what is worn.
    $all = @($items) + $new
    $File['items'] = @(
        @($all | Where-Object { $_['where'] -eq 'main' -and -not $_['pack'] } | Sort-Object { [int]$_['order'] })
        @($all | Where-Object { $_['where'] -eq 'main' -and $_['pack'] })
        @($all | Where-Object { $_['where'] -eq 'pack' })
        @($all | Where-Object { $_['where'] -eq 'worn' } | Sort-Object { [uint32]$_['slot'] })
    )
    $lines.Add("$label at 0x$('{0:X}' -f $Slot), as the world has it")
    return @($lines)
}

function Get-CharacterFileSupplies {
    # The supply lines of a file's items (the weenie types the sheet counts, or a 'Foci of' focus), every stack added: the same rule ConvertFrom-CharacterFileRows applies.
    param([Parameter(Mandatory)] $Items)
    $lines = [System.Collections.Generic.List[object]]::new()
    foreach ($line in @($Items | Where-Object { $_['where'] -ne 'worn' -and ($_['type'] -in $script:SupplyTypes -or ($_['type'] -eq 1 -and $_['name'] -like 'Foci of *')) } | Group-Object { $_['wcid'] } | Sort-Object { [uint32]$_.Name })) {
        $count = 0; foreach ($i in $line.Group) { $count += $(if ($i['rows'].Contains("int $script:StackInt")) { [int]$i['rows']["int $script:StackInt"] } else { 1 }) }
        $lines.Add([ordered]@{ wcid = [uint32]$line.Name; name = $line.Group[0]['name']; count = $count })
    }
    return @($lines)
}

function Compare-CharacterFileItems {
    <#
      The launcher's check of a loaded character against the file, row by row. -Source is the file's object (Read-CharacterFile) or a sheet as ConvertFrom-CharacterFileRows returns it with its items under 'items'; -Her is her
      sheet read back from the shard by the same reader. Items are paired as the load builds them: a worn item by its slot and weenie, a main-pack item and a side pack by kind and order, a side pack's item by its pack's
      pair and its order. Every property row and item spell of a pair is compared, except the rows the compare skips (Get-CharacterFileRowsNotCompared); an instance id that names the source stands for her guid.
      Returns one line per difference, naming the item and the row, and one for each item either side holds that the other lacks; none when her saved items are the file's. Then the augmentations and luminance.
      An item a growth took from the world (world = true) has the world's rows alone: the rows ACE adds to it in play, and the icon it gives it, are no difference.
    #>
    param([Parameter(Mandatory)] $Source, [Parameter(Mandatory)] $Her, [Parameter(Mandatory)] [uint32] $SourceGuid, [Parameter(Mandatory)] [uint32] $HerGuid, $SourceAugmentations = $null)
    $diffs = [System.Collections.Generic.List[string]]::new()
    function Get-Field($o, [string] $name) { if ($o -is [System.Collections.IDictionary]) { return $o[$name] } return $o.$name }
    function Describe($i) { "$((Get-Field $i 'name')) ($((Get-Field $i 'wcid')))" }
    $a = @($Source); $b = @($Her)
    $claimed = [System.Collections.Generic.HashSet[uint32]]::new()
    $pairs = [System.Collections.Generic.List[object]]::new()
    $packPair = @{}   # source pack guid -> her pack guid
    # Worn: by slot and weenie.
    foreach ($item in @($a | Where-Object { (Get-Field $_ 'where') -eq 'worn' })) {
        $mine = @($b | Where-Object { (Get-Field $_ 'where') -eq 'worn' -and [uint32](Get-Field $_ 'slot') -eq [uint32](Get-Field $item 'slot') -and [uint32](Get-Field $_ 'wcid') -eq [uint32](Get-Field $item 'wcid') -and -not $claimed.Contains([uint32](Get-Field $_ 'guid')) }) | Select-Object -First 1
        if (-not $mine) { $diffs.Add("worn $(Describe $item) at 0x$('{0:X}' -f [uint32](Get-Field $item 'slot')): she wears none"); continue }
        [void]$claimed.Add([uint32](Get-Field $mine 'guid')); $pairs.Add(@($item, $mine, "worn $(Describe $item) at 0x$('{0:X}' -f [uint32](Get-Field $item 'slot'))"))
    }
    # ACE numbers a container's items in two sequences, the ones that take a pack slot (a side pack, a focus: Container.cs:556-558 @95ef426d) and the others, and one kind's order says nothing of the other's.
    function Get-Place($i) { $r = Get-Field $i 'rows'; if ($r -and $r.Contains('int 53')) { return [int]"$($r['int 53'])" } return [int](Get-Field $i 'order') }
    function Get-SlotKind($i) { $r = Get-Field $i 'rows'; return ([bool](Get-Field $i 'pack')) -or ($r -and $r.Contains('bool 81') -and "$($r['bool 81'])" -eq '1') }
    # Main pack, then each side pack's items: by kind (the others first, the pack-slot ones after) and place.
    function Pair-Container($sourceContainer, $herContainer, [string] $where) {
        foreach ($isPack in @($false, $true)) {
            $sa = @($a | Where-Object { (Get-Field $_ 'where') -ne 'worn' -and [uint32](Get-Field $_ 'container') -eq $sourceContainer -and (Get-SlotKind $_) -eq $isPack } | Sort-Object { Get-Place $_ }, { [uint32](Get-Field $_ 'guid') })
            $sb = @($b | Where-Object { (Get-Field $_ 'where') -ne 'worn' -and [uint32](Get-Field $_ 'container') -eq $herContainer -and (Get-SlotKind $_) -eq $isPack } | Sort-Object { Get-Place $_ }, { [uint32](Get-Field $_ 'guid') })
            for ($i = 0; $i -lt [Math]::Max($sa.Count, $sb.Count); $i++) {
                $kind = if ($isPack) { 'pack slot' } else { 'item' }
                if ($i -ge $sb.Count) { $diffs.Add("$where $kind #$($i + 1) $(Describe $sa[$i]): she holds none there"); continue }
                if ($i -ge $sa.Count) { $diffs.Add("$where $kind #$($i + 1): she holds $(Describe $sb[$i]), the file holds none there"); [void]$claimed.Add([uint32](Get-Field $sb[$i] 'guid')); continue }
                [void]$claimed.Add([uint32](Get-Field $sb[$i] 'guid'))
                $pairs.Add(@($sa[$i], $sb[$i], "$where $kind #$($i + 1) $(Describe $sa[$i])"))
                if ($isPack -and [bool](Get-Field $sa[$i] 'pack')) { $packPair[[uint32](Get-Field $sa[$i] 'guid')] = [uint32](Get-Field $sb[$i] 'guid'); Pair-Container ([uint32](Get-Field $sa[$i] 'guid')) ([uint32](Get-Field $sb[$i] 'guid')) "$where pack #$($i + 1)" }
            }
        }
    }
    Pair-Container $SourceGuid $HerGuid 'main pack'
    foreach ($extra in @($b | Where-Object { -not $claimed.Contains([uint32](Get-Field $_ 'guid')) })) { $diffs.Add("she holds $(Describe $extra) ($((Get-Field $extra 'where'))) that the file does not hold") }
    foreach ($pair in $pairs) {
        $item = $pair[0]; $mine = $pair[1]; $label = $pair[2]
        if ([uint32](Get-Field $item 'wcid') -ne [uint32](Get-Field $mine 'wcid')) { $diffs.Add("${label}: weenie source $((Get-Field $item 'wcid')), hers $((Get-Field $mine 'wcid'))"); continue }
        $ar = Get-Field $item 'rows'; $br = Get-Field $mine 'rows'
        $keys = @(@($ar.Keys) + @($br.Keys) | Sort-Object -Unique)
        if ((Get-Field $item 'world')) { $keys = @($keys | Where-Object { $ar.Contains($_) -and $_ -ne 'did 8' }) }
        foreach ($key in $keys) {
            if ($script:RowsNotCompared.Contains($key)) { continue }
            $x = if ($ar.Contains($key)) { "$($ar[$key])" } else { '(none)' }
            $y = if ($br.Contains($key)) { "$($br[$key])" } else { '(none)' }
            # An instance id that names the source's character names hers on her item.
            $want = if ($key -like 'iid *' -and $x -eq "$SourceGuid") { "$HerGuid" } else { $x }
            if ($key -like 'float *' -and $x -ne '(none)' -and $y -ne '(none)') {
                $dx = [double]::Parse($x, [Globalization.CultureInfo]::InvariantCulture); $dy = [double]::Parse($y, [Globalization.CultureInfo]::InvariantCulture)
                if ([Math]::Abs($dx - $dy) -le 1e-9 * [Math]::Max(1.0, [Math]::Abs($dx))) { continue }
            }
            if ($want -ne $y) { $diffs.Add("${label}: $key source $x$(if ($want -ne $x) { " (so $want on hers)" }), hers $y") }
        }
        $sa = (@(Get-Field $item 'spells') | Sort-Object) -join ','; $sb = (@(Get-Field $mine 'spells') | Sort-Object) -join ','
        if ($sa -ne $sb) { $diffs.Add("${label}: spells source [$sa], hers [$sb]") }
    }
    return @($diffs)
}

function Compare-CharacterFileAugmentations {
    param([Parameter(Mandatory)] $Source, [Parameter(Mandatory)] $Her)
    $diffs = [System.Collections.Generic.List[string]]::new()
    foreach ($key in @(@($Source.Keys) + @($Her.Keys) | Sort-Object -Unique)) {
        $a = if ($Source.Contains($key)) { $Source[$key] } else { 0 }
        $b = if ($Her.Contains($key)) { $Her[$key] } else { 0 }
        if ($a -ne $b) { $diffs.Add("augmentation ${key}: source $a, hers $b") }
    }
    return @($diffs)
}

# ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------
# A loaded character's name (the owner's rule for a load: -Name if given, else the file's; a name that is taken or that ACE's name check would refuse is renamed by the rule below).
# ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------

# The suffixes a taken name takes, in order: Roman numerals, as a retail name takes one, and with no digit (a retail name has none).
$script:NameSuffixes = @(' II', ' III', ' IV', ' V', ' VI', ' VII', ' VIII', ' IX', ' X')
$script:MaxNameLength = 32

function Test-CharacterNameForm {
    <#
      The mod's character-name rule (ToolRequestParser.IsValidCharacterName, server/mod/Shared/ToolRequestParser.cs): 1 to 32 of A-Z, a-z, 0-9, space, apostrophe and hyphen, no space at either end. This is the form every tool of the
      mod takes a name in (a purge, a tell), a limit of ours and not of ACE's, which checks a new name only as Get-CharacterNameRuleText says. Also a letter first, as the launchers' own patterns require. Null when it passes, else why not.
    #>
    param([AllowEmptyString()] [string] $Name)
    if (-not $Name) { return 'the name is empty' }
    if ($Name.Length -gt $script:MaxNameLength) { return "the name is $($Name.Length) characters; the mod's rule is $script:MaxNameLength at most" }
    if ($Name -notmatch '^[A-Za-z][A-Za-z0-9 ''-]*$') { return 'the name must begin with a letter and hold only letters, digits, space, apostrophe and hyphen (the mod''s rule, ToolRequestParser.IsValidCharacterName)' }
    if ($Name.EndsWith(' ')) { return 'the name ends with a space' }
    return $null
}

function Get-CharacterNameTakenSql {
    # ShardDatabase.IsCharacterNameAvailable (ACE.Database/ShardDatabase.cs:583-595 @95ef426d): a name is taken by a character that is not deleted and not pending deletion; MariaDB compares it case-insensitively (utf8mb4_general_ci).
    param([Parameter(Mandatory)] [string] $Name)
    return "SELECT COUNT(*) FROM ``character`` c WHERE c.is_Deleted = 0 AND c.delete_Time = 0 AND c.name = '$($Name -replace "'", "''")';"
}

function Get-CharacterNameCreatureSql {
    # WorldDatabaseWithEntityCache.IsCreatureNameInWorldDatabase (ACE.Database/WorldDatabaseWithEntityCache.cs:264-282 @95ef426d): a creature weenie (WeenieType 10) whose Name (PropertyString 1) is the name; ACE asks it when its property creature_name_check is on (the default).
    param([Parameter(Mandatory)] [string] $Name)
    return "SELECT COUNT(*) FROM weenie w JOIN weenie_properties_string s ON s.object_Id = w.class_Id WHERE w.type = 10 AND s.type = 1 AND s.value = '$($Name -replace "'", "''")';"
}

function Get-CharacterNameRuleText {
    # The rule in words, for the docs and the log.
    return @(
        'A loaded character takes -Name, else the file''s name. The name is checked as ACE checks a new character''s (CharacterHandler.CharacterCreateEx, ACE.Server/Network/Handlers/CharacterHandler.cs:50-70 @95ef426d):'
        '  1. the taboo table (taboo_table, on by default): TabooTable.ContainsBadWord on the name in lower case, by word, each banned pattern as a regex with * for any run; this launcher cannot read the dats, so the build host applies it before it creates the character and fails by name when it bans the name (TODO(character-file-taboo))'
        '  2. creature names (creature_name_check, on by default): no creature weenie in the world database may bear the name (WorldDatabaseWithEntityCache.IsCreatureNameInWorldDatabase)'
        '  3. availability: no character of the name that is neither deleted nor pending deletion (ShardDatabase.IsCharacterNameAvailable)'
        'and as the mod takes a name (1 to 32 of letters, digits, space, apostrophe and hyphen, a letter first).'
        'A name that fails 2, 3 or the form takes the first of these that passes all three: the name with " II", " III", " IV", " V", " VI", " VII", " VIII", " IX", " X" after it (the name cut short to keep 32). None passing is an error.'
        'The name the build replaces (Dora, whose live copy the build deletes first) is not taken by itself. The old and new names are logged.'
    )
}

function Resolve-CharacterName {
    <#
      The name a loaded character gets (Get-CharacterNameRuleText). -Wanted is -Name or the file's name; -IsTaken and -IsCreatureName are scriptblocks taking a name and returning whether the shard holds a character of it and
      whether the world holds a creature of it (the launcher builds them from Get-CharacterNameTakenSql and Get-CharacterNameCreatureSql); -Replacing is the one name the build deletes first, never taken by itself.
      Returns @{ Name; Wanted; Renamed; Reasons } with one reason per candidate that failed. Throws by name when none of the candidates passes.
    #>
    param([Parameter(Mandatory)] [string] $Wanted, [Parameter(Mandatory)] [scriptblock] $IsTaken, [Parameter(Mandatory)] [scriptblock] $IsCreatureName, [string] $Replacing = '')
    $reasons = [System.Collections.Generic.List[string]]::new()
    $wanted = ($Wanted -replace '\s+', ' ').Trim()
    $candidates = @($wanted) + @($script:NameSuffixes | ForEach-Object {
            $cut = [Math]::Max(1, $script:MaxNameLength - $_.Length)
            ($(if ($wanted.Length -gt $cut) { $wanted.Substring(0, $cut).TrimEnd() } else { $wanted })) + $_
        })
    foreach ($candidate in $candidates) {
        $why = Test-CharacterNameForm $candidate
        if (-not $why -and $Replacing -and $candidate -ieq $Replacing) { return @{ Name = $candidate; Wanted = $wanted; Renamed = ($candidate -cne $wanted); Reasons = @($reasons) } }
        if (-not $why -and (& $IsCreatureName $candidate)) { $why = "a creature of the world database bears it (creature_name_check; WorldDatabaseWithEntityCache.IsCreatureNameInWorldDatabase)" }
        if (-not $why -and (& $IsTaken $candidate)) { $why = "a character of the shard bears it (ShardDatabase.IsCharacterNameAvailable)" }
        if (-not $why) { return @{ Name = $candidate; Wanted = $wanted; Renamed = ($candidate -cne $wanted); Reasons = @($reasons) } }
        $reasons.Add("'$candidate': $why")
    }
    throw "character name: no free name for '$Wanted': $($reasons -join '; ')"
}

function Get-CharacterLoadAccounts {
    # The accounts a load may build on: the ones whose characters the owner lets agents grant (CLAUDE.md, Accounts: Dora, and the Throwaway that is free to level or purge). The mod's item build refuses every other account (ItemBuildRules.Accounts); a test pins that the two agree.
    return @('dora', 'test-tools')
}

# ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------
# Her settings file, written from the source's.
# ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------

function New-CharacterFileSettings {
    <#
      Her settings file from the source's own Autopilot-<Name>.ini text: every line kept, but the window (pc_window, her runs' 1920x1080). A key the file lacks is added at its section's end. The buff-bot lines (Get-CharacterFileBotKeys) are kept as the source has them, each logged: she asks the bot for buffs as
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
        if ($l -match '^\s*([A-Za-z0-9_]+)\s*=\s*(.*?)\s*$' -and $Matches[1] -in (Get-CharacterFileBotKeys)) {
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

function Get-CharacterFileBotKeys {
    # The settings keys about the buff bot a loaded character keeps as its source has them (AutopilotSettingsFile's BuffBotKey, BuffBotWordKey and TaperKeepWithBotKey, and the bot's portals' key).
    return @('buff_bot', 'buff_bot_word', 'taper_keep_with_bot', 'koji_portals')
}

Export-ModuleMember -Function Get-CharacterFileRowsNotSent, Get-CharacterFileRowsNotCompared, Get-CharacterFileTables, Get-CharacterFileSql, ConvertFrom-CharacterFileRows, ConvertFrom-LiveCharacterSnapshot, Read-CharacterSheet, Get-CharacterFileNotCarried, New-CharacterFile, ConvertTo-CharacterFileJson,
    Get-CharacterFileDefaultPath, Read-CharacterFile, Format-CharacterFileSummary, Get-CharacterFileWorldSql, Add-CharacterFileItem, Get-CharacterFileSupplies, Compare-CharacterFileItems, Compare-CharacterFileAugmentations, Test-CharacterNameForm, Get-CharacterNameTakenSql,
    Get-CharacterNameCreatureSql, Get-CharacterNameRuleText, Resolve-CharacterName, Get-CharacterLoadAccounts, New-CharacterFileSettings, Get-CharacterFileBotKeys

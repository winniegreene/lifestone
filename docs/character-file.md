# The character file

A character can be written to a file and made again from it. One path does all three jobs: **save** (a character to a file), **load** (a file to a new character) and
**copy** (`tools\dora.ps1 -CopyOf <name>`, which is save and then load as Dora). The owner's rule (2026-12-18) was that characters be portable; the live test character
Dora is the character a load makes by default ([session.md](session.md) section 219).

| Tool | What it does |
|---|---|
| `pwsh -File tools\character-file.ps1 save -Character <name> [-Out <file>]` | Writes the character to `cache\characters\<name>-<UTC stamp>.json` (gitignored; a character file is never committed). Read-only. |
| `pwsh -File tools\character-file.ps1 show -File <file>` | Prints what a file holds and what it does not carry. |
| `pwsh -File tools\character-file.ps1 grow -File <file> -Level <n> [-Item <weenie id>@<slot>,...] [-Out <file>]` | Writes a new file of the same character at another level ([Growing a file](#growing-a-file)). Nothing is built. |
| `pwsh -File tools\character-file.ps1 load -File <file> [-Account dora\|test-tools] [-Name <name>] [-Allow]` | Makes a character from the file, through the server mod's verbs only. The default is Dora on `dora`. |
| `pwsh -File tools\character-file.ps1 -Rule` | Prints the rule that names a loaded character. |
| `pwsh -File tools\dora.ps1 -FromFile <file> ...` | The load as Dora, with every `dora.ps1` test (`-Hunt`, `-Walk`, ...) after it. With `-Plan` it prints the whole plan, reads no backend and starts nothing. |
| `pwsh -File tools\dora.ps1 -CopyOf <name> ...` | Saves `<name>`, then loads that file as Dora. One path: no second copy routine. |

`-FromFile` also reads a saved `lifestone-live-character-v1` level snapshot. The player, inventory and wielded rows are translated in memory using the character-file row reader. The original snapshot stays unchanged and the run's `character.json` holds the translated file. The snapshot's account name is not copied. A snapshot has no settings file of its own, so Dora follows the same source-name settings lookup and template fallback as any other load. The usual load restrictions still apply.

## The save

The save reads the shard by `SELECT`s only, through the read-only `server\runtime\mariadb-ace.cnf` (`tools\lib\CharacterFile.psm1`, `Get-CharacterFileSql`). It never reads
`server\runtime\secrets.json`, the account or its password. What it takes, from the tables listed by `Get-CharacterFileTables`:

- **The sheet:** level, total and unspent experience, skill credits, each innate attribute and its ranks and experience spent, each vital's ranks and experience, each skill's
  class (untrained, trained, specialised), starting level, ranks and experience, the spellbook, and the augmentations and luminance that are not zero.
- **Every item:** each worn or wielded item (its slot), each item of the main pack, each side pack and each item of each side pack, with its place, its order among its container's
  items of its kind (ACE's `PlacementPosition`, then guid), every property row (int, int64, float, bool, string, data id, instance id) and the spells on it.
  Text rows are read as hex, so a tab, a line end or a backslash in an inscription survives the client's batch escaping.

### The format (version 1)

```
{ "format": "lifestone-character", "version": 1,
  "saved": "<UTC time>",
  "source": { "name", "guid", "level", "commit" },       commit: the repository commit that wrote the file; a grown file adds "playsAs", its kind
  "notCarried": [ { "field", "why" } ... ],              every field left out, why, and how much the source held of it
  "sheet": { "level", "totalXp", "availableXp", "skillCredits",
             "attributes": [ { "id", "init", "ranks", "spent" } ], "vitals": [ ... ],
             "skills": [ { "id", "class", "init", "ranks", "spent" } ], "spells": [ ids ], "augmentations": { "int 326": 1 } },
  "items": [ { "guid", "wcid", "type", "name", "where": "worn" | "main" | "pack", "container", "slot", "pack", "order",
               "enchantments", "positions", "spells": [ "<spell> <probability>" ], "rows": { "int 5": "150", "string 1": "...", ... } } ] }
```

`items` is in the order a load builds them: the main pack's items in order, then its side packs, then each side pack's items, then what is worn. A row key is `<kind> <id>`
with the kind `int`, `int64`, `float`, `bool`, `string`, `did` or `iid` and the id ACE's property enum value; every value is a string. A reader refuses a file whose `format` or
`version` it does not know, by name. A grown file has a `grown` block too, and `"world": true` on each item put on from the world's rows ([Growing a file](#growing-a-file)).

### Not carried

Loading can set only what the mod's verbs and the game's own actions set, so these are listed in each file's `notCarried`, with the source's count where there is one:

| Field | Why |
|---|---|
| the account and its password | never read; the loader chooses the account |
| character guid, name and position | the loaded character is new: ACE gives it a guid, the loader names it, the build places and binds it |
| character and item enchantments | no verb sets one, and each runs on its own clock |
| item positions | where an item stood in the world |
| bind and recall ties | the build binds the new character at its home town's lifestone |
| quest flags | the mod's `quest stamp` adds a completion at the current time and cannot set a row's count or time (the file's `notCarried` says how many the source held) |
| titles, house, allegiance, friends, options | no verb sets any |
| palettes, textures, animation parts, emotes, generators | tables an item takes from its weenie; a rebuilt item gets its weenie's |
| augmentations and luminance beyond the heritage's innate Jack of All Trades | kept in `sheet.augmentations`; no verb grants one, so a file that holds one is refused by the load (`TODO(dora-copy-augmentations)`); a specialisation her creation does not buy is refused too (`TODO(dora-copy-specialise)`) |

## The load

`dora.ps1 -FromFile <file>` (what `character-file.ps1 load` runs) does, in order, and logs each:

1. Reads the file (a wrong `format` or `version` is refused by name) and writes the run's copy `cache\dora\<tag>\character.json`: the file and a `load` block (the name asked and
   given, the account, the order of creation). The file itself is never changed.
2. Names the character ([the name](#the-name)).
3. Writes her settings file from the source's own `Autopilot-<name>.ini` when it exists, else from Dora's template with no buff bot, each change logged (`New-DoraCopySettings`). She plays as the
   source does: `plays_as` is its own word, or the kind the file names, and the build takes her creation, her credits and her ladder from that role ([hazzard.md](hazzard.md)). The buff-bot lines are kept as the
   source has them, its round's word among them; the window is her runs', and `cheat_free = off` and `banks_with_buff_bot = off` stay hers whatever the source's file says.
4. Runs the headless build, `--scenario=dora-build --dora-file=<run copy> [--dora-character=<name>]` ([session.md](session.md) section 219): created with the file's innate
   attributes; given its experience; each stat raised to the experience the source spent on it; the skills it trained; its spellbook and none more; then **everything her creation
   gave her** goes: worn pieces back to the pack, then the pack clear drops them (an attuned item, which ACE refuses a player's drop of, and the side pack and foci her creation gave her, which take her seven pack slots, are taken out by the mod's `item remove`). This comes **before**
   the items, because a main pack holds 102 items (`Container.cs:527` @95ef426d) and a climber's file can hold 99 of them. Then **each item is built from its rows** by the mod's `item build`, in the file's order, in the container and place the file had it, worn or wielded in
   its slot. A load runs **no buff pass of its own**: the pass would burn components the file carries, and enchantments are not carried; her buffs come from her play, as the source's do (`buff_bot`).
5. The build's **Done step compares her sheet and what she carries to the file**, field by field and by weenie, and fails on any difference.
6. After the log off the launcher reads her back from the shard with the same reader as the save and **compares every item and every row** to the file
   (`Compare-CharacterFileItems`): worn items by slot and weenie, main-pack items and side packs by kind and order, a side pack's items by their pack's pair and order; every
   property row and item spell, with an instance id that names the source standing for hers. It names each difference. Not compared: the rows ACE moves on its own while an item
   is held or worn, `PropertyFloat 96` (save time) and `PropertyInt 107` (mana now), and the rows the pack sets (below).

Only a character on `dora` or `test-tools` can be built: the mod refuses any other account (below). A test (`-Hunt` and the rest) runs only on Dora; another character is the build
alone (`TODO(character-file-play)`).

### Growing a file

`character-file.ps1 grow` gives the character another level with no backend: the built headless host (`--dora-grow`, `DoraGrow`) grows the sheet by the plan of its kind (`BuildGrowth.Grow` with the role and the buff bot of the
settings a load would write), with the spells of its creation and those its learn plan calls a trip for by that level, and keeps everything it holds and wears. The new file says in its `grown` block that it was grown, from
what and to what, with each spell learned and its level; a level off the kind's ladder, a level under a skill the source has trained and a skill the plan never trains (`TODO(dora-grow-skill)`) are refused by name.

`-Item` first puts on items the source does not have, each by its weenie id and slot, from the world database's rows (`Add-CharacterFileItem`); what was worn there, or held in the same hand, goes to the main pack. A slot
the item is not worn at and a level it needs are refused by name, any other wield requirement is said and left to the load's wear step (`TODO(dora-grow-wield)`), and the compare after a load skips the rows ACE adds to such
an item in play.

### The wire: `item build`

```
@lifestone item build <wcid> <main|0xGUID> <position> <rows>
```

`<rows>` is one word with no space and no double quote: entries joined by `;`, each `<kind letter><id>=<value>` with the kind `i` int, `j` int64, `f` float, `b` bool (0 or 1),
`s` string (UTF-8, every byte but `A-Z a-z 0-9 - . _ ~` written `%XX`), `d` data id, `o` instance id, `p` spell (id and probability). At most 512 rows, 24,000 characters,
2,048 characters of text each. The grammar is `server/mod/Shared/ItemRowsWire.cs`, which both the client and the mod compile, so they cannot disagree.

The mod (`Verbs/ItemBuildVerb.cs`, rules in `Core/ItemBuildRules.cs`) refuses, each with its own code and no data:

| Code | When |
|---|---|
| `not-build-target` | the caller's account is not `dora` or `test-tools`: a climber's (`qwinnie`, `test`), the buff bot's and the baselines' never are |
| `unknown-wcid`, `not-creatable` | the world database has no such weenie, or `@ci` would not spawn it (the `item` verb's own check) |
| `unknown-property` | a row names an id ACE's enum for its kind does not define (`Enum.IsDefined`), or a spell the spell table lacks: named by kind and id, never dropped |
| `row-refused` | a row the pack sets itself: `iid 1` Owner, `iid 2` Container, `iid 3` Wielder, `int 10` CurrentWieldedLocation, `int 53` PlacementPosition |
| `not-your-pack` | the container is not a side pack in the caller's main pack |
| `no-room` | burden, or no free slot |
| `bad-args` | the word is not the grammar |

The item is the weenie's own biota (`WeenieConverter.ConvertToBiota`) with every property table replaced by the rows, made as ACE restores a saved object
(`WorldObjectFactory.CreateWorldObject(Biota)`), and put in the container at the asked place (`Container.TryAddToInventory`), with the client told as
`TryCreateInInventoryWithNetworking` tells it. A side pack is saved with the burden and value of what it holds counted in its own, so it is built at its weenie's own and each item
put in adds its own again (`Container.cs:520-528`). The reply names the new guid, the weenie, the name, the container, the position and the counts.

### The wire: `item remove`

```
@lifestone item remove <0xGUID>
```

ACE refuses a player's drop of an attuned item (`HandleActionDropItem`, `Player_Inventory.cs:1389-1393` @95ef426d), and a new character starts with some (Oil of Rendering, Blackmoor's Favor, the Pathwarden Token, the Calling Stone), which take slots of a main pack that holds 102 items. `item remove` (`Verbs/ItemRemoveVerb.cs`, rules in `Core/ItemBuildRules.cs`) takes one item out of the caller's main pack or a side pack by ACE's own consume path (`TryConsumeFromInventoryWithNetworking`: out of the pack, the client told, the object destroyed, the burden sent). It refuses, each with its own code and no data: `not-build-target` (the same two accounts as `item build`), `not-your-pack` (the guid is not an item in a pack of the caller's: a worn item, another character's, none), `not-removable` (the item holds other items) and `bad-args`. The load calls it for the attuned items its clear finds (`attuned-removed` in the log, after the item's appraisal says it is attuned) and for the side pack and foci her creation gave her (`pack-slot-removed`): a character has seven pack slots (`ContainerCapacity`, `Player.cs:173` @95ef426d), and a Sack and six Foci fill them before the file's own packs and foci are built.

### The name

The name is `-Name` if given, else the file's. The default load is **Dora on `dora`**, whom the build replaces (her old copy is deleted and purged once the new one is in the world).
A load under any other name or account makes a **new test character**, which is the owner's decision (CLAUDE.md, Accounts): the tool does it only with `-Allow`
(`-NewTestCharacter` on `dora.ps1`), which an agent gives only on the owner's word in chat.

A name is checked as ACE checks a new character's (`CharacterHandler.CharacterCreateEx`, `ACE.Server/Network/Handlers/CharacterHandler.cs:50-70` @95ef426d):

1. the taboo table (`taboo_table`, on by default): `TabooTable.ContainsBadWord` on the name in lower case. The launcher cannot read the dats, so ACE itself refuses a banned name at creation
   (`NameBanned`) and the build fails by that name (`TODO(character-file-taboo)`);
2. creature names (`creature_name_check`, on by default): no creature weenie of the world database bears the name (`WorldDatabaseWithEntityCache.IsCreatureNameInWorldDatabase`,
   `:264-282`), checked by `SELECT` on `ace_world`;
3. availability: no character of that name that is neither deleted nor pending deletion (`ShardDatabase.IsCharacterNameAvailable`, `:583-595`), checked by `SELECT` on `ace_shard`;

and as the mod takes a name (1 to 32 of letters, digits, space, apostrophe and hyphen, a letter first). A name that fails takes the first of ` II`, ` III`, ` IV`, ` V`, ` VI`, ` VII`,
` VIII`, ` IX`, ` X` after it (the name cut short to keep 32) that passes; none passing is an error. The old and new names are logged. `tools\character-file.ps1 -Rule` prints it.
Run live against the shard on 2026-12-17, `Qwinnie` came back `Qwinnie II` (the real Qwinnie bears the name).

## Why the old clone verb failed (2026-12-17)

`@lifestone item clone "Qwinnie" 0x800001AA` answered `unknown-character` while Qwinnie was online. The verb asked ACE's `PlayerManager.FindByName` (`PlayerManager.cs:516-532`), which
reads a dictionary of names, `playerNames`. `PlayerManager.ProcessDeletedPlayer` (`:484-502`) does `playerNames.Remove(offlinePlayer.Name)`: it removes the **key**, not the deleted
player's entry. When a climber is re-created, the new character is added under the name, then the old one (the same name) is purged, and that removes the new one's key. Only a
log off and a log in puts it back (`SwitchPlayerFromOnlineToOffline` and `SwitchPlayerFromOfflineToOnline`, `:395-450`). `ACE_Log.txt` of the live server:

| Time | Line |
|---|---|
| 2026-12-16 11:46:41 | `[LOGIN] ... character Qwinnie (0x500001B2)`: the new Qwinnie |
| 2026-12-16 11:46:48 | `[PURGE] Character 0x500001B1:Qwinnie ... @lifestone char purge`: the old one, the same name |
| 2026-12-16 to 2026-12-17 | no Qwinnie `LOGOUT`: she has played without a log off (the sprint runs with no intervention) |
| 2026-12-17 20:16:54 | `item clone "Qwinnie" 0x800001AA #a47 -> unknown-character` |

The 135 clones that worked (2026-12-10 and 2026-12-14) came after a log off and a log in of Qwinnie since her last purge (the 12-14 reload at 14:58:31). Tells are unaffected:
`PlayerManager.GetOnlinePlayer(name)` scans the online list, not `playerNames`. The 2026-12-10 `b40-copy-hive` run was a different fault (the client's read of the clone, "not among what
she holds"), not this one. The clone verb is removed: a load names no live source, so nothing asks `FindByName`.

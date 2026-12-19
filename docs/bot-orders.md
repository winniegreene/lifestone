# Koji's orders: the buff bot's desk and the MCP's bot tools

M7, beside the instruction slices (docs/instructions.md). Koji the Enchanter, the real buff bot (M6 item 17, account `buffbot`,
`--scenario=bot-run`), keeps a small desk of his own: a picture of himself that any MCP server reads, and an inbox of orders
that only the owner's MCP role writes. One other writer runs on the owner's standing rule: `tools\koji-reset.ps1` (CLAUDE.md,
"Accounts") writes `drop` orders with `force` for every piece a re-created climber banked, one at a time. It is not the steer
desk: his windowless client runs no autopilot, and his orders are his own kinds, read by his own reader.

## 1. What it is for

- **Read him:** his stage, the round in hand, his place and vitals, his ledger (tapers, scarabs, pyreals, every payer's
  credits), his bank (pieces held by giver), and every item he carries with its object id.
- **Order him:** add buff round credits to a character, drop an item, give an item to a character beside him.

## 2. The folder and its files

His desk folder is `<runtime>/buffbot/desk/` beside his ledger and his bank's notebook (`server/runtime/buffbot/`, gitignored).
His host makes it on start (`src/Lifestone.Headless/BotDeskFiles.cs`); the rules are in `src/Lifestone.Client/Session/BuffBot/`
(`BotOrderDesk`, `BotOrders`, `BotOrderClerk`, `BotPicture`), which do no file I/O.

| File | Written by | When |
|---|---|---|
| `status.json` | him | every 2 s while his desk is open (`BotOrderDesk.PictureSeconds`), and once more with `desk.open: false` and `desk.closed_why` when his run ends |
| `inventory.json` | him | when what he carries changes; its `version` rises, and `status.pack.inventory_version` names it |
| `inbox/<seq>-<id>.json` | the MCP | one order a file, written whole to a `.tmp` and moved in (the run folder's rule) |
| `taken/` | him | each answered order file, moved there after its final report |
| `outbox/<id>.json` | him | the order's report, rewritten at each change of state |

An order file: `v` 1, `id` (the steer desk's id rule), `kind`, `by` (must be `owner`), `why` (required but for ping),
`issued_utc`, `expires_s` (5 to 600: how long it may wait to start), `dry_run`, `guard.character_guid` (his object id from
`status.json`; required but for ping) and `args`. Any field or argument his reader does not know is refused by name.

A report: `v`, `id`, `kind`, `state` (`running`, `done`, `failed`, `refused`, `expired`), `name`, `detail`, `at_utc` and
`evidence` (what his check read).

His desk refuses, by name: a file named otherwise (moved to `taken/` unread, and logged), a file over 16 KB (`too-large`), a
file older than his run (`restarted`: nothing is replayed), anything his reader refuses, a guard naming another character
(`wrong-character`), a take-by already past (`expired`), more than 16 orders waiting (`queue-full`), and a file the disk will
not give up for 30 polls (`unreadable`). An id already reported acts once. After a restart, every report still `running`
becomes `refused:restarted`.

## 3. The kinds

| Kind | Arguments | What he does |
|---|---|---|
| `ping` | none | answers `done:pong` at once |
| `credit` | `character`, `count` (1 to 100), `guid` (optional) | adds `count` credits to the character's count in his ledger, as that many Platinum Scarabs given would; saves the ledger; if the character is online (in his view or heard this run) tells them their count with his usual line, which her client already reads |
| `drop` | `item`, `count` (optional), `force` (optional) | drops any one item he carries or wears where he stands; with a `count` under the stack, that many (ACE's split to the ground) |
| `give` | `item`, `character`, `guid` (optional), `count` (optional) | gives the item, or `count` of a stack, to the character |

**Finding the character** (credit): in his view first, then among the people heard in this run, then in his ledger, then in his
bank's notebook; the first place that knows the name decides, case-blind. Two object ids of one name there (a character
deleted and made again keeps its name and gets a new id) are refused `ambiguous`, naming both ids; the order's `guid` picks
one. He is never credited himself (`self`). A give's receiver must be in his view (`not-in-view`): ACE gives only to someone
it can reach. A receiver is always a player: ACE's player object ids, `0x50000001` to `0x5FFFFFFF`
(`ObjectGuid.IsPlayer`, ACE.Entity/ObjectGuid.cs 21-36 @95ef426d).

**A drop takes any one item, with two said in so many words.** A worn or wielded item (`worn`) and a banked piece (`banked`:
only its giver has it back, M6 D144) are refused unless the order carries `force: true`. ACE takes a worn item off before it
drops it, and refuses an attuned item (`HandleActionDropItem`, WorldObjects/Player_Inventory.cs 1370-1420 @95ef426d; the check
after then reports `failed:not-seen` with ACE's answer). A banked piece goes whole, and the notebook strikes it once it has left
his pack. A side pack goes only empty (`a-pack`: what is in it would go with it; drop those first). Never more than the stack
holds (`bad-count`).

**A give** takes only what he carries, never what he wears, and a banked piece only whole to its giver (`banked-for-another`
otherwise); the notebook strikes it once it has left his pack. `force` is a drop's alone.

**When:** a credit or a ping is answered within a second. A drop or a give waits (`running:waiting`) until he has no cast,
round or bank give in hand, is planned again against his live pack, then acts (`running:acting`), and is checked after: the
item left his pack, or its stack shrank by the count (`done:dropped`, `done:given`, else `failed:not-seen` with ACE's answer).
One order acts at a time. A dry run reads everything and acts on nothing (`done:checked`).

## 4. The picture

`status.json`: `at_utc`, `boot_utc` (a new value is a new run), `desk` (`open`, `closed_why`, `kinds`, `waiting`, `in_hand`),
`character` (`guid`, `name`, `level`), `stage`, `doing` (in words: idle at his post, buffing whom and which line, walking back
to his post, an order, his own upkeep), `phase` (the desk's: Idle, Busy, Leaving, Away), `rounds`, `moving`, `place` (`cell`,
`metres_off_post`, `post`), `vitals` (`health`, `stamina`, `mana` as [current, most]), `round` (`for`, `profile`, `line`,
`lines`, or null), `ledger` (`tapers`, `scarabs`, `pyreals` counted from his pack, his kit's lines `tapers_restock_under`,
`tapers_restock_to`, `tapers_low`, `scarab_keep`, `fee_level` from `BuffBotWire`, and `payers` with their credits), `bank`
(`held`, and `by_giver`: each giver's pieces with their numbers, names and inscriptions), `pack` (`main_free`, `main_capacity`, `items`,
`burden`, `inventory_version`, and `packs`: each pack's items, capacity and free slots).

The sprint matches `status.json`'s `process_id` and `boot_utc` to the headless client it started. The ledger
includes `opening_tapers` from the live pack before upkeep, and `kit_notes` and `kit_notes_target` for his own
trade notes. Banked items do not count toward these supplies.

`inventory.json`: `at_utc`, `version`, `character`, `packs`, `totals` (items, burden, tapers, scarabs, pyreals, banked and
appraised pieces), and `items`, each with `guid` (the id an order names), `name`, `wcid`, `stack`, `where` (main, side, worn),
`container`, `kind` (worn, pack, banked, material, other), `burden`, `value`, what the server described the object with
(`item_type`, `valid_locations`, `priority`, and `icon`: `id`, `underlay`, `overlay`, `type`, `effects`), for a banked piece `banked` (`number`, `giver`,
`giver_guid`, `given_utc`, `inscription`: the words its giver wrote on it, empty for none; docs/session.md section 216), `appraised`, and `stats` once he has examined it.

**Full stats.** While he is free (no cast, round, bank give or order in hand), his client examines the items he carries one at a
time, as a player would (ACE answers the appraisal of anything in his own pack in full): first every item not examined yet, then
each again once its stats are older than 30 minutes (`StatsRefreshSeconds`: a worn item's mana and enchantments move), no sooner
than 0.5 s apart. An examine that brings no appraisal is logged and not asked again before that refresh. `stats` (`BotItemStats`)
names the main stats: `item_type`, `level`, `workmanship`, `material`, `value`, `burden`, `stack_size`, `max_stack_size`,
`armor_level`, `protections` (the eight), `damage`, `damage_variance`, `damage_type`, `weapon_speed`, `weapon_skill`, `weapon`
(the whole profile), `elemental_damage_mod`, `spellcraft`, `arcane_lore`, `resist_magic`, `mana` [current, most], `uses`,
`healing_boost`, `boosted_vital`, `wield_requirements` (type, skill, difficulty), `spells` and `enchantments` (id and name from
the dat spell table), the use text and descriptions; and `raw`, every table the server sent (ints, int64s, bools, floats, strings,
data ids, the spell book) by property id. `TODO(m7-bot-stat-names)`: the raw ids are numbers; naming them needs ACE's enum names
ported with their header and listing. The file is rebuilt only when an item, its place or its appraisal changes.

`bot_status` adds `age_s` (on the server's clock), `stale` (past 20 s) and `online` (a fresh picture of an open desk: his client
writes it only while he is in the world).

## 5. The MCP's bot tools

Start the server with `--mcp-bot-dir=server/runtime/buffbot/desk` (registered in `OptionCatalog.Mcp`). Without it no bot tool
is listed.

| Tool | Roles | Does |
|---|---|---|
| `bot_status` | all | his `status.json`, with `age_s` on the server's clock and `stale` past 20 s |
| `bot_inventory` | all | his `inventory.json`, filtered by `kind` and `query` (part of a name or of a banked piece's inscription), 100 items a page without stats; `stats: true` adds each item's stats, 10 a page; `item: <guid>` answers one item with its stats |
| `bot_report` | all | one order's report by id |
| `bot_order` | owner | writes one order and waits up to `wait_s` (0 to 100, default 20) for its report: `{id, final, report}` |

`bot_order` reads the order with his desk's own reader before writing (a refusal writes nothing), refuses `bot-stale` when his
picture is missing, closed or older than 20 s (`TODO(m7-bot-stale-s)`), and allows 30 orders in 10 minutes in one server
process. A drop or give that waits for a round answers `final: false`; follow it with `bot_report`.

## 6. Live use and the scratch proof

His running client writes no picture and reads no orders until it is restarted from a build with this desk; stopping and
starting him is the owner's call. Not seen live yet: the picture's write by his running client, a credit, a drop and a give on
his real pack.

Until then the MCP can be run against a scratch picture written by his own writer from copies of his files:
`tests/Lifestone.Mcp.Tests/BotScratchDeskTool.cs` (Tier=Tool, never in the default run) reads a folder outside the repository
named by `LIFESTONE_BOT_SCRATCH` holding copies of `koji-ledger.json` and `buffbot-bank.json`, and two read-only SELECTs' output
(`items.tsv`: every item he and his side packs hold as last saved; `self.tsv`: his level, item slots and cell), and writes
`<folder>/desk/`. Its `moving` says it is a scratch picture, not his live state; his vitals, round and item stats are null
there (the stats come only from his own examine in a live run).

```text
dotnet src/Lifestone.Mcp/bin/Debug/net10.0/Lifestone.Mcp.dll --mcp-run-dir=<scratch>/run --mcp-bot-dir=<scratch>/desk
```

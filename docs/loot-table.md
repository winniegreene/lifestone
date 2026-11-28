# The loot table

`tools\loot-table.ps1` runs ACE's own loot generator offline over a creature's corpses and writes, for each ground,
what every kind of item a corpse shows sells for. The fight's loot rule reads the table so that she leaves on the
corpse the sell loot that better loot of the same ground would push out of her pack before the trip, instead of
picking it up and dropping it again. It sits beside the fight simulator ([fight-sim.md](fight-sim.md)) and boots ACE
the same way; the rule that sends agents to such tools is in `CLAUDE.md`, "Numbers come from the corpus".

## What it is

- **The server's code.** For each corpse the tool builds the creature from its world-database weenie
  (`WorldObjectFactory.CreateNewWorldObject`, its wielded treasure rolled) and gives it what
  `Creature_Death.cs` `GenerateTreasure` (646-709, ACE 95ef426d) puts on a corpse:
  - `LootGenerationFactory.CreateRandomLootObjects` over its `DeathTreasure`;
  - its wielded treasure of the drop flags (`creatures_drop_createlist_wield`, read from the shard's config);
  - its create list, through `Creature.CreateListSelect`.

  Rares are not rolled: `Corpse.TryGenerateRare` needs a killer, and ACE rolls one only for a creature above the
  killer's level or at 100 and over (`Creature_Death.cs` 591-605).
- **Priced where she sells.** Each item's payout is the client's own `MageLootThresholds.PayoutOf` at the ground's
  vendors (the profile's `vendors`, their `buy_price` and `buys_item_types`): ACE's `max(1, floor(rate x Value + 0.1))`
  at the best buyer of the item's type (`Vendor.cs` 591-598), 0 when no vendor of the ground buys it. A coin stack pays
  its Value.
- **Seeded.** ACE's per-thread random source is seeded for each creature from `--seed` (`AceOffline.Seed`, as
  `fight-sim`'s `AceRandom`), so one seed draws the same corpses in every run.
- **What it never does.** It writes no database (ACE's cached reads and EF queries only; no `PropertyManager.Initialize`,
  no `GuidManager.Initialize`), opens no socket, enters nothing into a world and saves nothing. Any agent may run it,
  from any worktree, beside the live server.

## The key: what she can tell apart at the corpse

The client reads a corpse's items from their CreateObject (`WorldObject_Networking.cs` `SerializeCreateObject`,
ACE 95ef426d; the client's `Lifestone.Net.Types.WeenieDesc`). It carries the name, the weenie class id, the icon, the
item type and, when set, the Value, the burden, the stack size, the workmanship, the material, the valid locations,
the UI effects and a scroll's spell. Cantrips, item spells, wield and activation requirements and the Arcane Lore
need an appraisal, which the loot step makes only for casters and wearables.

The table is keyed by `CorpseLootKey`: the weenie class id, the item type, and whether the UI effects are set. The
loot factory sets `UiEffects.Magical` on every magic item (`LootGenerationFactory_Magic.cs` 18), so the flag tells a
magic piece from a plain one before any appraisal. The name adds nothing the weenie class does not, and the Value and
burden need no key: the corpse shows them exactly, so the live rule prices each item by its own.

## How to run it

```powershell
pwsh -File tools\loot-table.ps1 ground tusker-barracks                  # a ground's targets, priced at its vendors
pwsh -File tools\loot-table.ps1 creature 1629 --sell-at tusker-barracks # one creature
pwsh -File tools\loot-table.ps1 rank                                    # every ladder ground (rungs and alternates)
pwsh -File tools\loot-table.ps1 rank --level 74 --dungeon-fit <fit.tsv> --top 10
pwsh -File tools\loot-table.ps1 help
```

- `--corpses N` (default 3000) is split over the ground's creatures by weight: a ground's targets (or an outdoor
  ground's creature table) count equally; a dungeon-fit row's creatures by its counts.
- `--dungeon-fit` reads a `fit.tsv` of `tools\dungeon-fit.ps1` ([dungeon-fit.md](dungeon-fit.md)), takes its first
  `--top` open dungeons, finds each named creature's weenies by exact name (a name several weenies carry shares its
  count evenly) and prices them at the band's first ladder ground's vendors.
- The outputs go to `cache\loot-table\` of the main checkout (gitignored): `<ground>.json` (the table the client
  reads), `<ground>.md` (the same for a reader) and, for `rank`, `summary.md`.

## The table

Per key: the samples a corpse, the Value's mean, spread and range, the mean burden, the payout's mean and spread, the
payout per burden, its share of the corpse's payout, and the share of its samples a standing rule leaves on the corpse
whatever the price (a piece that needs a defence skill; a potion). Below that, the steps: the items, burden and payout
a corpse at or over each payout per burden of Lifestone's own grid. The JSON also keeps every sampled item she could
sell, as `[payout, burden, slot]`, which the rule fills the room from.

## The rule

The fight's loot rule (`MageLootRules.Plan`) gets the table's floor for each corpse (`CycleLoad.TableFloor`,
`LootTable.FloorFor`):

1. **The room.** The burden she may add before the load line at the cycle's ramp end (the top on a comfortable
   ground, else the base line: `CycleLoad.LineAt`), and the main pack's free slots.
2. **The corpses left.** The cycle's own corpse rate so far times the seconds to the ramp's end (the hour, or the buff
   bot's trip when it comes first). It is read after 10 corpses and 300 s of the cycle, Lifestone's own bounds.
   - **The opening.** Before that, the rate is the one her last cycle on this ground read; on a ground with none, the
     lowest rate any ground's cycle read (`CycleLoad.CarriedRate`). The lowest is the choice that leaves the least. The
     rates are kept between sessions in the autopilot's checkpoint (`AutopilotCheckpoint.CorpseRates`, read back by the
     character's guid at each start, `autopilot loot: the corpse rates carried from ...`), so a session's first cycle
     has them too. The table's line and the left items' lines name the carried rate and where it came from. Without
     the carry, the opening took what passed the flat floor while her pack sat near its line, and the next better
     finds' swaps dropped it within minutes.
   - **No floor.** With no rate read in this session or carried from an earlier one, or with no hour load, there is
     no floor and the log says why.
3. **The fill.** The room is shared out as a burden budget b and a slot budget s a corpse. Every sold sample is scored
   by its payout over the share of the two budgets it uses, `payout / (burden / b + slot / s)`, and taken best first
   until the table's own corpses' budgets are spent. The score of the first that does not fit is the line T.
4. **The floor.** An item is worth its room when its payout reaches `T / b` a burden unit plus `T / s` a slot.
   Spell components and money take no main-pack slot (`LootTable.UsesSlot`: they go to the components pack or merge
   into a held stack).

Plain sell loot whose shown payout is under the floor is left with the verdict `TableFloor` and the numbers in its
decision line. The check sits after every standing rule of `docs/autopilot-rules.md`, "Gear and supplies", so none of
them changes: money is always taken; a quest's want, a scroll she reads, a piece with a useful Major or better cantrip, a kit stone, a keep-aside
find and a wear upgrade are kept whatever the floor; a potion, a ditched drink and a piece that needs a defence skill
are left as before; an item with no Value shown is left as unknown.

The client does no file I/O: the host (the game's `AutopilotHost`, the headless host) hands `LootTableStore.Use` its
`LootTableFolder` over the checkout's `cache/loot-table`, and the store parses each ground's text once. A ground with no
table file, or a host that supplied none, runs without a floor and names `TODO(loot-table-missing)` once.

## The reference cycle

The reports' "take" and "leave" and the summary's floor are worked out for one reference cycle, the options
`--capacity`, `--start-burden`, `--slots`, `--top-percent`, `--minutes` and `--corpses-per-hour`. The defaults are
Qwinnie's at the Crater Caves in sprint run 18b (`cache/m6/sprint/run18b/step3-levelup.log`): "burden 13420 of
26850, 92 free slot(s)" at 20:29:38 UTC, and 206 corpses looted between 20:29:47 and 21:58:30 UTC (139 an hour); the
top is the hour load's default 150% after 60 minutes (`CycleLoadSettings`). The live rule never reads them: it reads
her own cycle.

## Not settled

- The fill is a greedy fill by one combined score, not the best packing; on a ground where the burden and the slots
  bind at once it can leave a little payout.
- A trip that comes before the ramp's end (supplies, a death) makes the floor too high for that cycle.
- A potion of a drink she uses is counted as left (true while the stamina dance covers her mana).
- Kit stones and the cantrip pieces are counted in the fill like sell loot, though the rule keeps them aside.

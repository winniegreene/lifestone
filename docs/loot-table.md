# The loot table

`tools\loot-table.ps1` runs ACE's own loot generator offline over a creature's corpses and writes, for each ground,
what every kind of item a corpse shows sells for. Only the tool reads the tables: its `floors` command works out the
`[Loot]` lines of her settings file from them ("Her loot floors" below), and the fight's loot rule reads those lines,
never a table. It sits beside the fight simulator ([fight-sim.md](fight-sim.md)) and boots ACE the same way; the rule
that sends agents to such tools is in `CLAUDE.md`, "Numbers come from the corpus".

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
burden need no key: the corpse shows them exactly, so the loot rule prices each item by its own.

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
- The outputs go to `cache\loot-table\` of the main checkout (gitignored): `<ground>.json` (the table `floors`
  reads), `<ground>.md` (the same for a reader) and, for `rank`, `summary.md`.

## The table

Per key: the samples a corpse, the Value's mean, spread and range, the mean burden, the payout's mean and spread, the
payout per burden, its share of the corpse's payout, and the share of its samples a standing rule leaves on the corpse
whatever the price (a piece that needs a defence skill; a potion). Below that, the steps: the items, burden and payout
a corpse at or over each payout per burden of Lifestone's own grid. The JSON also keeps every sampled item she could
sell, as `[payout, burden, slot]`, which the floor search and the reference cycle fill the room from.

## The floor of a cycle

The reports price a kind against the floor one load cycle sets (`LootTable.FloorFor`, for the reference cycle below):

1. **The room.** The burden she may add before the cycle's top line at its end, and the main pack's free slots.
2. **The corpses left.** The cycle's corpses an hour times its minutes.
3. **The fill.** The room is shared out as a burden budget b and a slot budget s a corpse. Every sold sample is scored
   by its payout over the share of the two budgets it uses, `payout / (burden / b + slot / s)`, and taken best first
   until the table's own corpses' budgets are spent. The score of the first that does not fit is the line T.
4. **The floor.** An item is worth its room when its payout reaches `T / b` a burden unit plus `T / s` a slot.
   Spell components and money take no main-pack slot (`LootTable.UsesSlot`: they go to the components pack or merge
   into a held stack).

## Her loot floors

The owner's ruling of 2026-12-17 ([autopilot-rules.md](autopilot-rules.md), "Her loot floors"): the loot floors are
her own figures, one line a ground in her settings file's `[Loot]` section ([session.md](session.md) section 220),
worked out here offline, so that a client without `cache\loot-table\` keeps the same floors.

- **The line.** `ground-key = F, R`: the least payout an item must fetch at the ground's best buyer and the least
  payout a burden unit (`MageLootThresholds.PayoutOf` over its burden). An optional `| F, R` is the pair once she buffs
  herself and no longer visits the buff bot (`BuffBotCover.SelfBuffs`, the cut-over's own read, at each corpse).
  `default = F, R` serves a ground with no line. If neither line exists, a climber on a quest uses the line for
  the main hunting ground at her current level. If that line is also absent, or a regular hunt has neither
  line, the rule keeps its usual value-per-burden threshold with no minimum payout.
- **Quest fights.** This covers kill tasks, trophy hunts, scripted fights and kills along a quest walk. At
  level 95, for example, an unlisted Dryreach uses the Tusker Armory line. Between grounds, the current
  location determines whether a ground's price line applies. The journey's starting profile (often
  Holtburg Outskirts) has no say in prices along the road. The actual ground's buyers still
  set prices. If it lists none, the inherited line uses the normal hunting ground's buyers. This filters
  ordinary sale loot. Quest objectives, gear upgrades, rares and requested salvage keep their existing rules.
- **In play** (`LootFloors.Apply`, the one place; `FightOptions.LootThresholdsFor` at the fight's start, and the loot
  step's `PlanRules` at each corpse and at the cantrip fetch's check before, through `MageLootRules.WithFloors`). A
  line always applies: its F is the payout floor, and its R is checked on the payout a burden unit in place of the value
  per burden floor (which goes to 0). The payout is at the ground's buyers on every ground, with a `loot` section in
  its profile or without one, as the search prices it. Every other loot figure stands. A coin pile under `smallest_coin_pile` is left
  (`MageLootVerdict.SmallCoinPile`); `off` leaves every pile. An old file's `floors` line is retired: it is kept out
  with one `a line kept out` warning, and the rest of the section stands.
- **The figures** (`floors`, below). For each ground, over its measured corpses an hour times `--hours`:
  - the sale slots are the main pack's free slots at the cycle's start, less the share of its 102 slots the fill
    leaves empty (`--fill-percent`, rounded up), less the finds kept to look at a corpse times the corpses, less 2 for
    new salvage bags (`LootFloorSearch.SaleSlots`);
  - the pair is the F on a grid of 250 and the R of 0, 5, 10, 15, 20, 25, 30, 40 and 50 that keep the most table
    payout whose items fit the sale slots and whose burden fits `--burden-room` (`LootFloorSearch.Best`). Only the
    sold samples that take a main-pack slot count. For each R the lowest F that fits is taken; a tie in payout takes
    the higher R.
- **Her file's lines** (`AutopilotSettingsFile.FirstLootLines`, the same in every first file: Qwinnie's, Winnie's and
  Dora's templates under `tools/templates/`): the 25,000-corpse tables (seed 0) and run m6r18's rates
  (`cache\loot-floors\inputs-m6r18.tsv`), an hour at 80%, with the Cavern on the Cave's rates, the Habitat on the
  Abode's, the Quarters and Temple Fort Tethana on the Barracks', and the Holding and the Black Spawn Den on the
  Armory's; the three last grounds also carry their four-hour pair. For the Redoubt, use 4 pyreals per unit of burden.
  With 39,640 missing and 3,632 of 7,950 burden at the first corpse after collection, the cash rule asked
  for 39,640 / (1.5 × 7,950 − 3,632) = 4.78. Rounding down the minimum lets the live shortfall decide
  while it is larger and still filters cheap heavy pieces as it falls. Too few corpses were measured on the
  Outskirts, the Retreat, the Burrow and the Sho den, so their lines carry the floors their ground profiles held, as
  payout; the section's last comment line gives the conversion.

### Crater Caves

The first-file setting `crater-caves = 10500, 50` uses a full 16-mote hunt from December 20, 2026.
The 402 recorded opens in that hunt yielded 1,067 ordinary sale decisions in the log, including
finds refused for room. The search uses the recorded buyer payouts and burdens. It excludes items that
had their own keep or refusal rule. The main pack started with 74 free slots. Allowing 21 empty slots,
two salvage bags, 12 scrolls, 16 equipment finds and five slots for the mote chain left 18 for sale.
The starting burden left 2,695 units at the load line.

On the same grid as the other grounds, the best pair for that budget admitted 18 sale candidates
worth 207,359 pyreals at 1,493 burden. This is a replay of logged prices. It does not model changes
in the subsequent fights or guarantee that all 18 items fit as equipment changes. The setting applies
to new files. An existing file keeps its own lines and fallback.

When several drops would make room for one ordinary sale item, their combined sale proceeds must
be lower than the find's payout. A single lighter replacement can still free burden. Wanted items,
equipment upgrades, cantrips and salvage keep their own rules.

To work the lines out again:

```powershell
pwsh -File tools\loot-table.ps1 floors --tables <tables> --inputs <inputs.tsv> --hours 1 `
    --rates-of tusker-cavern=tusker-cave,tusker-holding=tusker-armory
```

The inputs are a TSV with the columns `ground`, `measured_on`, `kills_per_hour`, `kept_to_look_per_corpse` and
`free_main_slots_at_start`; `--tables` defaults to `cache\loot-table`. Each line ends in a comment with its items,
burden, payout, sale slots and the rates' source, and a ground whose sale slots nothing fits gets a comment instead.
A command that takes `--out` runs the built dll directly (`dotnet cache\loot-table\bin\Lifestone.LootTable.dll`,
after one run of the script has built it): PowerShell reads a `--out` or `-o` given to the script as its own common
parameter (`-OutVariable`, `-OutBuffer`) and refuses it.

## The reference cycle

The reports' "take" and "leave" and the summary's floor are worked out for one reference cycle, the options
`--capacity`, `--start-burden`, `--slots`, `--top-percent`, `--minutes` and `--corpses-per-hour`. The defaults are
Qwinnie's at the Crater Caves in sprint run 18b (`cache/m6/sprint/run18b/step3-levelup.log`): "burden 13420 of
26850, 92 free slot(s)" at 20:29:38 UTC, and 206 corpses looted between 20:29:47 and 21:58:30 UTC (139 an hour); the
top is the hour load's default 150% after 60 minutes (`CycleLoadSettings`).

## Not settled

- The fill is a greedy fill by one combined score, not the best packing; on a ground where the burden and the slots
  bind at once it can leave a little payout.
- A potion of a drink she uses is counted as left (true while the stamina dance covers her mana).
- Kit stones and the cantrip pieces are counted in the fill like sell loot, though the rule keeps them aside.

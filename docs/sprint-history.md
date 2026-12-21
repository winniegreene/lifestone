# Character history for a sprint

`tools/sprint.ps1` keeps a private archive under the sprint output folder, by default
`cache/sprint/<time>/history/`. Each character has a folder named by its eight-digit
hexadecimal GUID. A recreated Qwinnie gets a new folder. A reconnect keeps the sprint ID.
Each save is a standalone JSON file. The recorder creates no database tables or rows.
Keep the folder private because it includes the account name, inventory and quest data.
Keep it with the run or copy it before clearing the cache.

## Use a level in FightSim

From the checkout, select a numbered file for the level and build you want.
A level file captures the transition. A later build file includes changes such as training,
a new weapon or buffs. Both work with any command accepting `--her-sheet`.

```powershell
$save = 'cache/sprint/<time>/history/<guid>/level-072/0000134-level.json'
pwsh -File tools/fight-sim.ps1 her --her-sheet $save
pwsh -File tools/fight-sim.ps1 matchup --her-sheet $save --pack 11540x2 --seed 42
```

FightSim still needs its usual local world and game data. It loads the character from
the file even if the current character has moved on. FightSim applies its usual
combat preparation. A saved character does not recreate the surrounding fight.

To check compatibility, run `sheet --live-round-trip --her-sheet FILE --sheet-file NEW_FILE --pack 11540x2 --seed 42`.
This writes a new live-format save from the restored player, restores that save, then
compares character figures and the seeded fight report.

## What the files mean

* `manifest.json` records the sprint ID, character name, target, UTC start and backend pins.
  `captures.ndjson` indexes server saves by GUID, sequence, level, previous level, reason,
  XP, UTC and relative path. `missed` counts sequence gaps. `closed.json` gives the final
  server save count. A missing close record or leftover temporary file warrants a check.
* `<guid>/level-NNN/NNNNNNN-<reason>.json` is a versioned copy of ACE's character,
  player, carried items, pack contents and equipped item rows. The mod samples the
  in-memory player on the world thread at login and on each observed level change.
  It also saves after two seconds of settled changes in spending, spell count, enchantment
  count or equipment, and on observed deaths, quest count changes and logout.
  A single award crossing several thresholds produces one actual state. The index
  retains the jump. No intermediate builds are invented.
* `<guid>/level-NNN/client-<boot>-<seq>.json` adds a time-stamped view of the character,
  objective, inventory, skills, spells, buffs, equipment, quests and house. The first
  settled hunt after changes records a combat-ready view. A level that arrives before
  that view sets `superseded`. Client and server observe independently. Join by sprint,
  GUID, level and UTC, checking XP when comparing the two.
* `<guid>/events.ndjson` contains one JSON object per line. Combine it with client
  snapshots in sequence order within a boot. Configuration records contain the client
  build, settings and overrides. Forecasts preserve the rating inputs, alternatives,
  estimates and reasons. Match outcomes by boot, decision pass and actual ground.
  Hunt XP/hour uses XP gained in hunt phases. Wall XP/hour divides that same XP by
  the full interval including travel, recovery and trips. Phase XP is an attribution by
  time, so a delayed reward may appear under the following phase.
* Inventory movements use item GUIDs. Action records carry outcomes, time, coin and
  burden. Scheduled spawn returns and observed sightings are separate events. Incident
  samples retain up to 60 seconds before a death, retreat, frame of at least 500 ms or
  pending action at least five seconds old, then 15 more seconds while connected.
  Samples include position, target, attackers, damage, vitals, healing decisions,
  pending actions by type and repeated query counts. Overlapping triggers extend the window.

## Activation and older runs

A cold sprint start installs this checkout's mod. On a running backend the launcher checks
the local capture connection before resetting Koji or recreating the character. An older
backend needs a cold start after its current run ends. The mod uses a current-user named
pipe. The launcher owns the files and removes its request at shutdown. After a crash,
check that the launcher named in `server/runtime/sprint-capture.json` has exited before
removing a stale request. Client writes run in the background and log failures and drops.

For a sprint already running on an older build, `tools/watch-sprint-saves.ps1` can observe
a specified desk boot and GUID without restarting anything. It saves `level-NNN/sheet.json`
through FightSim's read-only export, verifies the actual saved GUID and level, and retries
while the server save lags. These sheets use the same `--her-sheet` argument. Its
`client.json` sections have independent timestamps. It can miss a short level between
server saves and cannot recover earlier states. Its capture log is in the character folder.

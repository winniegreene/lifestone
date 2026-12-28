# Dungeon fit: which dungeons a character can run

One command takes a character's sheet and answers which dungeons of the world that character can run, and what each
pays an hour. The sheet can be the character as the shard last saved it, or a what-if sheet on top of it: different
attributes, skills, vitals, level, spells, caster or quest flags.

It joins three tools that already exist:
- the dungeon maps ([dungeon-maps.md](dungeon-maps.md)): every dungeon of the world, with its rooms, spawns and best
  fight spots;
- the fight simulator ([fight-sim.md](fight-sim.md)): ACE's own combat code, offline;
- a cache, so nothing is worked out twice.

## Automatic discovery

The game discovers embedded areas and the character's proved grounds under
`user://grounds/<character>/` and `cache/auto-ground/ready/<character>/`. An explicit
`--autopilot-grounds-dir` selects the supplied folders. A ground still needs an allowed
entry in `[Grounds]` for automatic hunting.

The world scan writes `discovered-grounds.ini` beside `fit.tsv` with commented candidate keys
and their estimated XP per hour before travel. It leaves the character's settings untouched.

For a new dungeon, the generated key is `auto-` followed by the map key from the world index.
For example, `auto-colossus-foundry-portal-5457 = auto` requests that map. When `climb.ps1`
finds allowed generated keys without an explicit grounds directory, it checks for missing
or stale proofs. It runs the offline world scan with `-Rating` once if needed, builds only
the requested destinations and checks the approaches and walks. An existing character sheet,
local world data and the normal toolchain are required for this preparation. The game rejects
an invalid proof. Discovery never grants permission to hunt an unlisted area.

## Running it

```powershell
pwsh -File tools\dungeon-fit.ps1 -Her Qwinnie
pwsh -File tools\dungeon-fit.ps1 -Her Qwinnie -Set "War Magic=420,Life Magic=400,health=300,level=80"
pwsh -File tools\dungeon-fit.ps1 -Her Qwinnie -Quests "BlackSpearTemple_Flag"
pwsh -File tools\dungeon-fit.ps1 -Her Qwinnie -Wield "Minor Smoldering Atlan Wand" -With "Lightning Bolt VII"
pwsh -File tools\dungeon-fit.ps1 -Her Qwinnie -BoltsOnly
pwsh -File tools\dungeon-fit.ps1 -Her Qwinnie -Nearest -Level 80    # her latest numbers, ranked as if she were 80
pwsh -File tools\dungeon-fit.ps1 -Her Qwinnie -Rating               # the rating in place of the simulator's fights
```

`-Rating` is the fast path: her numbers come from the client's closed-form rating, the kills and packs steps are not
run, and the ranking takes one round. The first scan also builds the world maps. It tests rooms
and jumps before it writes the first dungeon file. The map log beside the cache directory records
each phase. Later characters can reuse the completed maps. How far the rating is
from the simulator, and what it does not rate yet, is [rating.md](rating.md), "Accuracy" and "The ground rating". Its
run folder is keyed by the combat inputs and rating code, its `run.json` and `manifest.json` say `rating`, and `-Nearest` never picks it.

The report is `fit.md` in the run's `level-<N>` folder, and the command prints its path. `index.tsv` at the cache's
root lists every run.

Like the fight simulator, it is safe to run anywhere:
- it reads the world and shard databases through ACE's own queries and writes neither;
- it opens no socket and starts no backend;
- it runs at BelowNormal, so it can run beside a live climb;
- any agent may run it, from any worktree (CLAUDE.md, "Numbers come from the corpus").

## What it does

1. **Her sheet.** `fight-sim sheet` restores her as the shard last saved her, applies the stand-ins, and writes the
   result as JSON. The file holds:
   - her level, attributes, vitals and trained skills;
   - her spell book, what she wields, and her enchantments without the time they have left;
   - the quests that let her through a portal;
   - her save, the rows she was restored from ([fight-sim.md](fight-sim.md), "Her sheet as a file").

   `-HerSheet FILE` builds her from a sheet file's save in place of the shard, for every simulator step. Use it when
   her save has moved on, as when a climber is re-created.

   The run key hashes the sheet including its level, the equipped item IDs and the count held by item class.
   This distinguishes same-named weapons, accounts for level-up refills and invalidates a cached fight when a
   component needed by the opener runs out. A different inventory order or stack split leaves the counts unchanged.
   The rest of the save and the portal quests are excluded. Three other inputs enter the key.
   - a hash of the simulator's sources and of the client folders it imports (`Session.Casting`, `Grounds`, `Mage`,
     `Scenarios`, `Vitals`);
   - the ACE build's `ACE.Server.dll`;
   - the world SQL, and the death model (`healed-<fights>` or `bolts-only`).

   A portal override with `-Level N` or `level=N` in `-Set` changes the entry check only.
   To compare the character at different levels, supply the corresponding saves.
2. **The world's dungeon maps.** The world walk's `maps` verb builds them once per key, which took 3 minutes on
   2026-11-22. The key is made of:
   - the world SQL's SHA-256;
   - each dat's name, size and time;
   - a hash of the maps code: `src/Lifestone.WorldWalk`, `src/Lifestone.Client/Session/Grounds/Maps`, and the draft
     that places the maps' generators and slots (`Grounds/GroundDraft.cs`, `Grounds/WorldSqlDump.cs`), without the
     spots verb's own files (`Spot*`, `WorldWalkOptions`).
3. **Her numbers.** `fight-sim kills` fights every creature kind the maps place: 2,580 on 2026-11-22. By default it
   also plays 200 fights with her heals at each size from one to six on her (`--healed`). The kinds are split over
   `-Workers` processes (default 4) and their files merged. In one process, for Qwinnie at level 71 on 2026-11-22, this
   took 21 minutes beside her live run.
4. **The ranking.**
   - The world walk's `spots` verb ranks every map for her and writes to the run's `level-<N>` folder
     (`--spots-out`). The maps folder is only read, so one maps build serves every character.
   - Each mixed pack it asks about is fought by `fight-sim packs`, split over `-Workers` processes (default 4). The
     first round for Qwinnie was 18,841 packs, which took 9 minutes over four processes.
   - The ranking then runs again, up to 10 rounds, until it asks about no pack it lacks. The verdicts open new walks,
     so each round asks about a few new packs. For Qwinnie the rounds after the first asked about 469, 140, 75 and so
     on, down to single figures.
   - The packs are kept by name in the run's `packs.json`, which every level's ranking shares, so a later round
     fights only the new ones.
5. **The report.** It writes:
   - `fit.md`: the best dungeons she can run, by the higher of the spot's figure and the round's, and the best ones
     shut to her with the reason;
   - `fit.tsv`: every dungeon that pays her, with the same landing figures as four columns (`bolts_land_min`,
     `bolts_land_max`, `magic_defense_min`, `magic_defense_max`) and its round's figures ("The tour");
   - `manifest.json`: what was run, what was cached, and how long each step took.

A second run with the same sheet and code reuses the maps, her numbers and the packs, so it runs only the ranking.
`-Refresh` works her numbers out again, and `-RefreshMaps` rebuilds the maps.

**A climber playing live** changes her sheet as she spends experience: 1 rank of Life Magic and 1 of Magic Defense
between 06:50 and 07:35 UTC on 2026-11-22. An exact key then rarely holds.
- When no run matches, the command names her nearest run (the latest made with the same simulator code and model)
  and how its sheet differs, then works her numbers out afresh.
- `-Nearest` reuses that nearest run instead, and the report names the differences.
- The check: `-Her Qwinnie -Nearest -Level 80` reused the morning's numbers ("LifeMagic 381 -> 382; MagicDefense
  153 -> 154; enchantments 60 -> 59") and finished in 8 minutes. Most of that was a one-time maps rebuild and ten
  small pack rounds.

## The verdict: "can run"

A dungeon is listed as one she can run when all of these hold:

- **She can get in.** A portal the world database places leads to it, and ACE lets her through it:
  - her level is within the portal's limits (Portal.cs:166-172);
  - for a quest-gated portal, she holds the quest and cannot solve it again (Portal.cs:246-255 @95ef426d), or
    `-Quests` names it. The list is read from her sheet each run, and the report prints it.
- **She can walk in.** The walk from the arrival to the spot is the spot ranking's own: the shortest walk over ways
  she can take, past packs she survives (docs/dungeon-maps.md), through doors she can open ("Doors" below).
- **She survives every pack at the spot.** With her heals (the default), a pack counts as safe when at most 1 fight
  in 100 is not won. "Not won" means she died, ran out of mana with some still alive, or stalled.
  - Those fights are the simulator's fights with her heals (`InFight.cs`). Every cast is chosen by the client's own
    rules: the emergency heal, the drains, the stamina-to-mana dance, the war pick for the bolt, and the fight's decider
    at each creature (its opener and the streak). Mana is counted, and a level her pack's components do not pay for is
    not offered (docs/fight-sim.md, "The vitals policy's inputs").
  - They run on the fight's clock (docs/fight-sim.md, "The clock"): each creature dies at its killing strike. dungeon-fit
    gives no waits, turns or start vitals, so every fight starts at her maxima, at contact, with no turn.
  - The bar is `rank`'s own healed bar.
  - With `-BoltsOnly`, a pack counts as safe at 1 death in 200 fights or fewer, with no heal and no mana count. That
    is the model the maps were checked against live.
- **Every shot in line is safe.** The fight shoots whatever target is in a clear line, so a place where one such shot
  brings a pack she does not survive is no spot (docs/dungeon-maps.md, "Every shot in line").
- **The spot pays.** Its figure is the experience an hour she makes standing there: what reaches her, killed with the
  fastest of the spells the client's fight casts at each creature (docs/fight-sim.md, "The war pick"), with the
  recovery between fights and her seconds between kills ("Between kills" below).
- **The round pays.** Beside the spot's figure the report gives what she makes walking the dungeon as a round of stops
  ("The tour" below). The dungeons are listed by the higher of the two.

Buffing and town trips are in neither figure.

**Her bolts land.** Each bolt goes through ACE's resist roll: her War Magic against the creature's Magic Defense, its
buffs in (SpellProjectile.cs CalculateDamage → WorldObject_Magic.cs TryResistSpell, MagicDefenseCheck). A resisted
bolt is a cast that did nothing, so the figure above already counts the misses. The report's "Her bolts land" column
shows the share that land on the kinds at the best spot, lowest to highest, with their Magic Defense. It is read from
the kills file's `land` and `magic_defense`; fizzles are a separate roll. For example, on 2026-11-22, with her War
Magic at 386, `fight-sim matchup "Bronze Statue of a Shadow" --her Qwinnie` gave Magic Defense 377, and 56.7% of her
bolts landed. The cell reads "not known" when no kind at the spot has a land figure. Numbers worked out before these
fields existed are never reused, because the simulator's code is part of the run's key.

## Doors

The ranking walks only through doors she can open (`SpotRanking.ShutDoors`, `SpotDoors.cs`). The command passes
the world SQL, her Lockpick and her sheet to the spots verb (`--world-sql`, `--lockpick`, `--sheet`). The door facts
are read once a run (`SpotDoorFacts`): each placed row's facing, and the weenie's lock, use, key code and reset.

- **The walk.** Her walk starts at the arrival. It goes from each room's entry to the start of each way and each
  inner portal, and along the way's line. A straight step that crosses a door's plane passes that door. The plane
  is square to the door's heading, the row's facing turning +Y, and the crossing must be within 1.5 m of the door
  (the route's `DoorReachMetres`) and a storey of its height. The door must open to her from the side she comes from.
  A door that stands mid-room splits the room in two: Mount Lethe Magma Tubes' Door 0x70146056 stands halfway
  along the corridor 0x01460201.
- **ACE's rule** (`SpotRanking.DoorOpens`):
  - **Open or locked.** ACE places a door open when its weenie has DefaultOpen 34. It places it locked when the
    weenie has Locked 3 or DefaultLocked 35 (Door.cs `SetEphemeralValues`).
  - **A use.** Using a door opens it when it is unlocked, or when she stands behind it, in the Quadrant.Back of its
    facing (`Door.ActOnUse`).
  - **A key** unlocks it when her item's KeyCode 13 matches the door's LockCode 12 and that code is not empty, or
    when the item opens any lock (`Lock.Unlock`). Her keys are read from her save in the sheet.
  - **Her Lockpick** unlocks it when she is trained, the door's ResistLockpick is under 9999 (`Lock.IsPickable`),
    and her tries open it within the bar. This is the route's rule ("Routes"): `SkillCheck.GetSkillChance`, 20
    tries of a Plain pick, failing at most 1 time in 100. The Lockpick is her sheet's when trained, else
    untrained, so she cannot pick; `-Lockpick` gives a what-if.
  - **A door she may not use** (ItemUseable No) opens only when a lever or plate linked to it fires
    (landblock_instance_link). Its activation calls the door's `ActOnUse` with her as the user
    (`WorldObject.OnActivate`), so the door must also be unlocked or she behind it. A lever or plate opens its door
    once her walk reaches it, and the walk is then redone.
- **Behind a door.** A room, slot or place that the walk reaches with every door open, and not with her doors, is
  behind a door. The ranking leaves out its slots: they bring no shot and no pack. It leaves out its places too, and
  the walk takes none of the ways shut to her. `spots.json` gives each dungeon's `behind_doors`: the rooms, the doors
  and why each stays shut, and the kinds behind them. `fit.md` names them for the dungeons it lists ("Behind a
  locked door").
- **Not modelled.** A door opened by an emote is not modelled: an NPC's or a lever's emote that unlocks it
  (`TODO(dungeon-fit-door-emotes)`). The ranking does not time a lever door's reset either; the route does. Without
  `--world-sql`, the spots verb names `TODO(dungeon-fit-doors)` and walks every door as open.

## Between kills

The healed run gives `spots` both the simulated fights and `--session-sheet` from the same run.
The planner and simulator use the same pull limits and recovery rules. Where the map key
matches a hunting ground, the simulator times the targets the live bot would choose.
ACE still supplies its own fight times, damage, mana costs and pack trials. A failed
simulation can veto a pull. A win from full bars cannot override a failed live check.
Direct `spots --kills` without a session sheet retains the standalone calculation.

The hunt clock ends each kill at impact. Earlier casts wait for recoil, while the final
release overlaps the time to impact and handling the corpse. This matches
`KillTiming.KillSeconds` in `tools/fight-sim/KillEnds.cs`. Only residual damage and
mana use need recovery time. Passive regeneration runs through casting, flight, loot
and each tour's walking time. Level-up refills follow ACE's `Player_Xp.CheckForLevelup`
(`docs/session.md`, FreshRefill). Spread the bars above the pull lines over a level's
worth of kill XP using the character XP table. The refill estimate never enters the
survival test. A quest award or assisted kill can change the actual timing.

A kill costs her more than its casting and its recovery. The ranking adds her pace (`SpotPace`), measured in one live
run: Qwinnie in the Tusker Armory with her loot on, 2026-11-26T22:02Z to 2026-11-27T03:52Z
(`cache/m6/sprint/run-fresh-r3/step3-levelup.log`; 16,598 s of fight windows and 1,157 kills by the fights' own end
lines; docs/session-log.md section 217 has the measure).

| Seconds a kill | Live | In the ranking |
|---|---|---|
| Casting at the creature | 8.17 (an opener 4.07, bolts 4.10) | the simulator's `seconds_per_kill` and the bolt's flight: 6.24 for an Armored Tusker |
| Heals and mana | 1.51 (heals 0.78, the stamina-to-mana press 0.41, Revitalize 0.32) | the simulator's recovery: 0.59 |
| Where she stands | 3.13 (looting 1.22, reading looted scrolls 0.74, the pauses round them 1.17) | `StandSecondsPerKill`, 3.13 |
| The tour's walks | 1.54 (walking 0.95, the pause before each walk 0.60) | worked out from the map ("The tour") |
| All | 14.35 | |

- **A hold spot keeps** the first three rows, 12.81 s of the 14.35 s. It drops the tour's walks. The hold ran
  report-only in that run, so this is read from the tour's lines, not from a held fight.
- **A walk** takes 2.22 s before it starts (`WalkPauseSeconds`: 692 s over 312 walks, the runner's `run_s` less the span
  from `run started` to `run ended`). She then moves at 6.53 m/s, 60% of her 10.84 m/s run (`WalkSpeedShare`: 8,808 m
  in 1,350 s; her Run 313 to 336 by the log's `her Run N: rate` lines).
- **One who swings has his own pace** (`SpotHer.LivePace`, `SpotPace.MeasuredSwinging`): 2.85 s where he stands, 0.65 s
  before a walk and three quarters of his run, measured in three runs of the swordsman, 18,888 s of fight windows and
  1,714 kills. He walks to no creature that comes to him ([rating.md](rating.md), "On a ground").
- **`TODO(dungeon-fit-pace-derived)`:** these are the seconds of a run or three, used for every dungeon. They are
  not worked out from what a creature drops, her loot rule, ACE's pick-up motions and the runner's steering. The spots
  verb prints the TODO each run, and `--pace=STAND,PAUSE,SHARE` gives other figures (`--pace=0,0,1`: none).
- **The simulator and the live fight disagree on the kill itself.** When this was measured the simulator's kill was
  bolts only: 6.24 s for an Armored Tusker and 0.59 s of recovery (`kills.json`, wcid 22611). Live she spent 8.17 s a
  kill casting at the creature and 1.51 s on heals and mana. The live fight opened with a vulnerability on 854 of 1,155
  targets (5.51 s an opener, then 1.37 bolts; 1.89 bolts on the targets it did not open on, 2.72 s a bolt). The
  simulator's `seconds_per_kill` now plays the opener (docs/fight-sim.md, "The opener") on the inputs the fight holds
  before it measures; the live fight decides on its measured cast cycles, mana rate and damage taken, so the two can
  still differ ("Open" below). A kills file written before the simulator played the opener has none in it, so a cache
  entry from then is out of date.
- **A kill ends at its strike.** `seconds_per_kill` runs from the first try to the strike that kills (docs/fight-sim.md,
  "The kill"): the last cast's 1.0 s wait after its effect is not in it. The death figures do the same: a creature of a
  pack stops attacking her at the strike that kills it, 1.0 s sooner than before ("The clock"), so a packs or kills file
  written before then judged each pack a little harder. dungeon-fit runs `kills` at contact
  (`--distance` not given), so the flight in the ranking is the spot ranking's own, from each spot's distance. A kills
  file written before this counted that 1.0 s, so a cache entry from then is out of date.

## The tour

A dungeon whose best spot leaves her idle pays more walked than held. `SpotRanking.Rank` works out a round of stops
beside the best spots:

- **The stops** are each room's place with the most slots in line, among the places that score. Each is safe by the
  spot's own rules: her walk to it, the pack where she stands, and every shot in line.
- **The round** starts at the best spot. It goes on to the nearest stop that adds a slot, by the map's walk over the
  ways she can take. A slot in line from two stops counts at the first. One who swings has it tried from each of his
  twelve best spots and the best round kept (`SpotHer.TourStarts`; [rating.md](rating.md), "On a ground").
- **Its walking** is its metres at her run's share over a routed walk, and the pause before each leg ("Between kills").
  Her run speed is the client's own for her Run skill (`MotionInterpreter.RunAnimSpeed` times her run rate; the kills
  file's `run_skill`).
- **Its kills.** A slot is killed once a round when the round is at least its return time, and in that share of the
  rounds when it is shorter. So the round's seconds are the smallest that hold its walking and her time on the kills
  that are back: `P = W + sum(min(1, P / R) x busy)`.
- **Where it ends.** After each stop the round is closed back to the first and priced. The round kept is the one that
  pays most, so a stop that costs more walking than it brings is left out, and a dungeon where no round beats the best
  spot keeps the spot's figure.

The report's `fit.tsv` carries `tour_xp_per_hour`, `tour_kills_per_hour`, `tour_stops`, `tour_slots`, `tour_walk_m`,
`tour_round_s` and `tour_reason`; `best-spots.json` lists each dungeon's stops.

**The check on the figures**, for Qwinnie at level 68 (her run `2411e05658aa`, ranked on 2026-11-27 with the maps
rebuilt by the way check):

| Tusker Armory | Kills an hour | XP an hour |
|---|---|---|
| The best spot, 14 slots in line | 140 | 11,200,000 |
| The round: 8 stops, 29 slots, 190 m and 360 s | 290 | 23,185,124 |
| Live, while she fought (the log above) | 250.9 | 20.1 M at 80,000 a kill |

The round walks 13% of its time and 6.6 m a kill. Live she walked 12% of her fight time and 7.6 m a kill. What
separates the round's 290 kills an hour from the live 250.9 is the kill itself: with the live kill's 2.85 s added
(`spots --pace=5.98,2.22,0.602`) the round pays 243 kills and 19,474,481 XP an hour, 3% under the live rate.

An earlier check of the spot alone: at level 70 the ranking gave the Tusker Armory 11.2 M XP an hour, and her live
rate there was 10,947,192 XP an hour (run 13's cycle line, `cache/m6/sprint/run13/step3-levelup.log`,
2026-11-22T02:51:13Z).

## The what-if sheet (`-Set`)

`-Set` takes `Name=N` entries separated by commas:

- an attribute: Strength, Endurance, Coordination, Quickness, Focus, Self;
- a skill by ACE's name, spaces allowed: "War Magic", "Life Magic", "Creature Enchantment", "Mana Conversion",
  "Magic Defense", "Melee Defense", "Run" and so on;
- `health`, `stamina` or `mana`, the maximum;
- `level`, which opens or shuts the portals' level limits. ACE's damage and resist rolls do not read it.

How the figures are applied:
- A figure is the one ACE reads with her enchantments in: the "buffed" column of `fight-sim her`.
- `Name.base=N` sets the figure before her enchantments.
- Each figure is reached by her ranks, raised or lowered one at a time, so ACE works out the result itself.
- Attributes are set first, because skills and vitals are worked out from them; then skills, then vitals, then level.
  For example, lowering Focus from 270 to 250 took her War Magic from 380 to 375 before `War Magic=420` raised it.
- A skill she has not trained is trained in memory, and the printed line says so.
- Nothing is saved: the shard is never written.

`-Bars`, `-Wield`, `-Wear`, `-Enchant`, `-With` and `-Quests` are the simulator's `--bars`, `--wield`, `--wear`,
`--enchant`, `--with` and `--quests`.

## A build at any level (`-Build`)

A build is a character as created: her six starting attributes. The tool grows it to any level by the climber's own
rules, puts it on a saved character in memory, and ranks the world for it. That answers questions like "how would she
do with 10 Endurance instead of 100, at level 50?".

```powershell
pwsh -File tools\dungeon-fit.ps1 -Her Qwinnie -Build cache\dungeon-fit\builds\endurance-10.json -Level 50
pwsh -File tools\fight-sim.ps1 grow --her Qwinnie --build cache\dungeon-fit\builds\endurance-10.json --build-level 50
```

**The build file.**

```json
{ "name": "10 Endurance, 100 Coordination", "base": "Qwinnie",
  "start": { "Strength": 10, "Endurance": 10, "Coordination": 100, "Quickness": 10, "Focus": 100, "Self": 100 } }
```

- All six attributes must be given; "Willpower" is read as Self.
- ACE's own creation check applies: each attribute 10 to 100, and the sum no more than the heritage's attribute
  credits (PlayerFactory.ValidateAttributeCredits; 330 for her heritage, from the CharGen dat).
- `-Her` is the base: it gives her heritage, the skills she chose at creation, her spell book, what she wears and
  wields. The run's folder is named after the build file.
- `"plays_as": "fighter"` makes the build a swordsman, by the word of the settings file. Without it, or with `climber`,
  it is a war mage. The base must have the skills specialised that the kind's creation specialises, or the build is
  refused.

**Growing it** (`BuildGrowth`, in the client beside the spending rules). It makes the same projection the ladder
already makes of the climber (`SpellPlan`'s planned War Magic), for any starting attributes:
- the experience is the XpTable's total for the level;
- the skill credits are what the creation left plus each level's, spent on the climber's order (`SkillCreditPlan`),
  each skill trained once the credits cover it;
- the spend is the climber's planner (`MageSpendingPlanner.Compute`) with her shares, the ladder's caps, the Strength
  floor, the health floor bought on her way to the level from the build's own Endurance, and the buff pushes;
- the credit order, the shares and the buffs are those of the build's kind. A swordsman's build also counts the ranks his
  creation gives for nothing and the every-attribute and every-skill floors ([hazzard.md](hazzard.md)); a mage's does not
  (`TODO(dungeon-fit-build-floors)`).

The simulator then sets each attribute's starting value, ranks and experience, each vital's and skill's, her level and
her experience, through ACE's own fields. ACE works out every figure from them.

**The check.** Her own build (Strength 10, Endurance 100, Coordination 10, Quickness 10, Focus 100, Self 100), grown
to 73 on her saved buffs, against her saved sheet at 73 on 2026-11-22 (`fight-sim grow --her Qwinnie --build
qwinnie.json`):

| | Grown | Saved |
|---|---|---|
| War Magic, Life Magic | 383, 383 | 386, 385 |
| Creature, Item Enchantment | 328, 328 | 329, 328 |
| Mana Conversion | 283 | 285 |
| Max Health, Stamina, Mana | 262, 397, 417 | 264, 400, 417 |
| Endurance, Focus, Self | 274, 272, 281 | 276, 272, 282 |

Every rank is within 3 of hers.

**Her buffs (`-BuildBuffs`).**
- `self`, the default: her buffs as her own buff cycle casts them. This is the owner's rule for long hunts: she relies
  on her own buffs.
  - Every enchantment on her is taken off except her gear's cantrips and her vitae. A creature's debuffs are already
    off at the restore.
  - Then each line of the climber's cycle (`BuffProfiles.Climber`) that lands on her is cast on her by ACE, in the
    cycle's order: Focus, Willpower and Creature Enchantment Mastery first. The cycle's armour lines land on her gear
    and are not cast (`TODO(dungeon-fit-build-item-buffs)`).
  - Each line is chosen as the cycle chooses it (`BuffCycle.Choose`): its school trained, at the highest level her book
    holds whose cast chance on her skill now reaches the ladder's buff chance (`PlanBuffChance`). The walk goes round
    again while a line reaches a higher level on the skills the others raised.
  - Nothing is read from the buffs on her save, which are whatever stood the second it was written: a live run saves
    her between two passes, after a death or with the buff bot's lines on her.
  - `TODO(dungeon-fit-build-components)`: the cycle casts a level only when her pack holds its components, and her
    pack is a moment of a run too. The build counts every level's components as held.
- `base`: her buffs as saved, the buff bot's included.
- `bot`: the round the build's kind asks the buff bot for (`CharacterRole.BuffBotRound`), every line at its own level VII,
  then each line of its own cycle whose level is above the round's or that the round does not hold. A kind that buys its
  own buffs' ranks buys none for a line the bot covers.
- Her book on 2026-11-22 holds level VII of 26 of the 31 lines, and her own build at 73 casts all 31: 26 at VII and 5
  at VI (`fight-sim grow --her Qwinnie --build qwinnie.json --build-level 73`). Her own passes in sprint 16 cast level
  VII of 23 lines (the run's level-up log, "You cast ... on yourself").
- On those buffs her own build at 73 reads War Magic 377, Life Magic 382, Creature and Item Enchantment 327, and Magic
  Defense 154. The 10-Endurance build reads the same skills, with Max Health 217 against 262 and Coordination 155
  against 65.

**Not modelled yet.**
- `TODO(dungeon-fit-build-held-rules)`: the climber's Arcane Lore, caster and recipe rules read what she holds, so they
  are not in the plan. Arcane Lore and Alchemy keep the base's ranks at every level. Neither enters a fight.
- `TODO(dungeon-fit-build-load)`: the Strength floor wants the base's base Strength (what her load needed) at every
  level.
- `TODO(dungeon-fit-build-item-buffs)`: the buffs on what she wears are the base's.
- Her spell book and gear are the base's at every level. A spell she knows but cannot cast well is still chosen only by
  its cast chance (the war pick and the buff bar read it).

## Routes (`-Route`)

Before a character is sent on a quest, `-Route <key>` checks the whole chain in place of the ranking: can she travel
to each place, walk each dungeon to its goals and out, and survive the fights on the way.

```powershell
pwsh -File tools\dungeon-fit.ps1 -Her Qwinnie -Nearest -Route lady-aerfalle-easy
pwsh -File tools\dungeon-fit.ps1 -Her Qwinnie -Nearest -Route lady-aerfalle-easy -Level 60
pwsh -File tools\dungeon-fit.ps1 -Her Qwinnie -Nearest -Route lady-aerfalle-easy -Lockpick 360   # a what-if Lockpick
pwsh -File tools\dungeon-fit.ps1 -Her Qwinnie -HerSheet <sheet.json> -Route lady-aerfalle-easy   # on a kept sheet (-HerSheet)
```

A run fights the packs the route asks about for at most three rounds. When its last line still counts mixed packs to
fight, the same command again reuses the cached kills and packs and fights the rest.

The legs are read from the quest file's `route` when `src\Lifestone.Client\Session\Quests\quests\<key>.json` has one
(so the route checked is the one the quest's steps follow, held together by the quest's tests: session.md section 218),
else from `<cache>\routes\<key>.json`, a small untracked list written from the quest's notes, or from `-RouteFile`.
The world walk's `spots --route` takes either form. Each leg may name:

- `travel`: `travel_file` (a dungeon of the travel file, whose proven routes are listed), or the stops to reach in
  order: `via` places and a `to` place (`cell`, `point`) or `arrival` cell; without `to`, the dungeon's arrival;
- `dungeon`: the landblock whose map is walked, with `goals` (`name`, `cell`, `point`), `exit` (walk to the nearest
  exit too) and `start` (where the walk starts, else the arrival);
- `fights`: packs as `wcid x count` (`7372x1,7178x2`), each judged as the ranking judges a pack;
- `end`: where the leg leaves her, when no map says (an exit's destination, from its SELECT);
- on a goal, a fight or the leg: `needs` (the server events that must be on at that step), and `starts` and `stops`
  (the events her step there switches: a give, a death; from the emote's StartEvent 23 and StopEvent 24 actions).

**The world's events.** The quest switches server events as it goes, and a generator with a GeneratorEvent
(PropertyString 34) runs only while its event is on (ACE `CheckEventStatus`). The route starts from the event table's
states at world start (state 4 On; the live server's may differ) and applies each step's `starts` and `stops` in the leg
list's order: a leg's goals in order, then its fights, then the leg's own. Each goal is judged with the spawns standing
at its step (`RouteEvents`, `SpotRouteEvents.cs`): a generator whose event is off made none, unless it was on earlier and
its GeneratorEndDestructionType (PropertyInt 145) is not Destroy 2 or Kill 3, which remove the spawns when the event
stops (`DisableGenerator`, `ProcessGeneratorDestructionDirective`). A generator with no event, or one the event table
does not hold, always runs. The report gives each leg's events at its start and names, at each goal, the creatures not
standing there. A step whose `needs` are off at that point is blocked by name (a switch out of order), and a switch ACE
refuses (an event the table lacks or holds disabled) is `TODO(route-events)`.

`summoned` at the top lists the portals an NPC or a death summons (wcid, where it stands); their destinations and level
limits are read from the world SQL. The other slice's quest file can write the same list.

**Getting there.** The chain of portals from where the last leg left her is `AutoGround.WayIn`'s: the fewest portals,
then the fewest metres, every portal's level limit and quest at her level. An indoor cell is on the land when the cell
portals join it to a door of a building of the landblock's dat record (`BuildingCells`, `LandblockStatics.Buildings`, read
through `--dat-dir`, which the command passes), and a dungeon's cell on the same landblock is not (0xB5F0), as the
ground generator's search takes it (docs/session.md section 217.1, "the way in"). Without the dats the
route check names `TODO(route-buildings)`, and a portal in a building on a landblock with nothing else outdoors is taken
for a dungeon's: that was why the Aerlinthe Reservoir Portal (0x7B5EA00A, in the indoor cell 0xB5EA0102) read as
unreached. A stop the chain cannot reach with walks of at most 400 m is `TODO(route-long-walk)` when both ends are on
the land (the straight line's metres are given), else blocked. The route check reads the hand travel file only; the
quest places (docs/session.md section 217.8) are not read by it.

**Inside.** The walk is the ranking's own (`SpotFacts.Distances` with the ranking's ways: a jump her flight clears, a
drop that does not kill her, a pack she survives coming into each room), with the doors on it (`SpotRanking.Route`,
`SpotRoute.cs`). A door stands in a way when it is within 1.5 m of the way's line (the route's own setting). Its facts
are its weenie's and its row's, read from the world SQL:

- **A locked door** (PropertyBool Locked) opens to her Lockpick when 20 tries (a Plain pick's uses, weenie 513
  Structure) fail at most 1 time in 100, the packs' own bar. One try's chance is ACE's
  `SkillCheck.GetSkillChance` (1 - 1 / (1 + e^(0.03 (skill - ResistLockpick)))); each try uses up the pick, won or
  lost, and an untrained Lockpick is refused (Lock.cs). For a ResistLockpick of 162 that is Lockpick 117; for 402, 357.
  A ResistLockpick of 9999 or more, or none, is never picked (`Lock.IsPickable`): the key is named. ACE opens a locked
  door to a player behind it (`Door.ActOnUse`), so a locked door is open the way back. `-PickBonus` and `-LockTries`
  set the pick.
- **A lever or plate door** (ItemUseable No) opens only by what is linked to it (landblock_instance_link, the door
  the parent; ACE's link sets the child's ActivationTarget to the door, `Door.SetLinkProperties`). A lever her walk
  reaches opens it, and so does a pressure plate: her collision fires the plate (`PressurePlate.OnCollideObject`, for
  a player only), whose activation calls the door's `ActOnUse` with her as the user (`WorldObject.OnActivate`), which
  opens an unlocked door and shuts it again after its ResetInterval. Either is a stop: the lever's or the plate's room
  is reached first, and the walk from it to the door must fit in the door's ResetInterval at her run. A locked door
  is not opened by its lever or plate. The maps keep every plate a wall ([dungeon-maps.md](dungeon-maps.md), "The
  rules it applies"); the route walks straight over the plates of a room whose only plates open doors, since she
  steps on those on purpose, and names any other object the same plate fires. With the dats it reads each plate's
  wall as the maps' builder kept it (its footprint, her radius and the plate body's stop, `PlateKeepOff.ReachOf`), and
  with it: a leg in another room that only the walls of plates she steps on meet is walked straight too (a plate just
  past a doorway walls the room before it); and a doorway the map closed for a wall (`MapClosed` "wall") whose
  crossing meets only door plates, with no trap plate in either room, is a way again, the map's way back through it
  walked the other way, with the pack any way into that room meets (`SpotRanking.DoorPlateDoorways`). A door with
  several openers is opened by the one her walk reached first: a lever behind the door is reached only after another
  opened it.
- **Lever order.** Her walk is redone with each lever or plate it reaches pulled, until no new one is reached, so a
  lever reached by another way than its door, or past another lever door (a chain), opens its door in that order.
  Each lever stop names the trip to it from her start and the trap plates on that trip. When the walk back from a
  lever to its door passes another lever door again, that door must still be open: the walk from its own lever to
  this one and on to it fits its ResetInterval, or the goal is not known yet. A lever her walk never reaches is named
  with where it stands: no room of the map (a lever on a floor whose polygons another cell holds is walked to in the
  map's cell a body there stands in: [dungeon-maps.md](dungeon-maps.md), "Levers"; else, when a room lies under it, ACE's use check from right under it:
  `Position.CylinderDistance` of her body and its Setup against its UseRadius, PropertyFloat 54,
  `WorldObject_Use.IsWithinUseRadiusOf`), reached by no walk, behind the door it opens, or past her limits, which are
  named by the same rule as a blocked goal's.
- **A trap plate** (a plate that opens no door) fires what is linked under it and its own generator
  (`PressurePlate.OnActivate`, then `WorldObject.OnActivate` by its ActivationResponse, PropertyInt 83): a spell (CastSpell,
  its SpellDID) or a spawn (Generate, its generator's profiles, at most MaxGeneratedObjects 81). Her walk takes a way
  round the trap plates first (a way round the plate's wall, a standing jump over it her body walks); only when none
  reaches the goal does it walk over the trap plates she can take (`RouteTraps.Judge`, her sheet's figures, `--sheet`):
  - a projectile spell is judged on a bound: every projectile reaching her at its MaxDamage with a crit (1.5 times,
    `SpellProjectile.CalculateDamage`) and her resistances at 1; each lands by ACE's `MagicDefenseCheck` of the trap's
    ItemSpellcraft (PropertyInt 106) against her Magic Defense; her death chance is at most the chance enough land to
    take her health, and past the packs' bar it is a wall. Otherwise a stop: heal what it took;
  - a dispel (the spell row's number and max_Power) takes every enchantment ACE does not hold for an item
    (`EnchantmentManager.SelectDispel`, Duration -1 kept): a rebuff stop of her self-buffs (her enchantments' spells in
    her book). The other plates of a room with a dispel trap are judged on her base Magic Defense and health;
  - a negative mana boost takes her mana: a stop to regain it at her rest's rate (the simulator's `mana_per_s`);
  - a creature spawn is judged as a pack (`SpotRanking.Judge`), and its fight is a stop;
  - a beneficial spell (the SpellTable's flag) costs nothing; a plate that fires nothing costs nothing.

  A trap she cannot take stays a wall and is named with its numbers. Without her sheet, or for a trap whose facts or
  spell kind the route does not read, it stays a wall named `TODO(route-trap-sheet)` or `TODO(route-trap-kind)`.
- **A jump, a drop, a leap or a step** on the walk (a way of the map that is no walk: a pit, a standing jump over plates, a
  hop off a brink onto a floor below or across a gap, a doorway the room graph does not walk) is walked by her body
  (`MapWayLegs`, `PilotLegs`: [wayfinding.md](wayfinding.md), "Jump and drop legs"), with her Run and Jump from the kills
  file in the landblock's physics. A leg her body refuses is no way of hers: the walk goes round it, or the goal is
  blocked and the refusal is named with its numbers. A fall must leave her half her maximum health
  (`SpotRanking.FallHealthShare`, Lifestone's own margin) after ACE's falling damage on the body's own landing speed.
  Each leg's line names its keys (physics steps planned on the ghost and played on the body), its bar, its flight,
  its fall and its damage. Without the dats each such way is `TODO(route-jumps)`.
- **At each goal**, every shot in line from the nearest candidate is judged as the ranking judges a spot, on where
  she stands and the shots only: the walk in is the route's own.

- **An arrival's landing** (the portal's cell holds no floor at its point, [dungeon-maps.md](dungeon-maps.md),
  "Arrivals") is no walk: it is named, with its fall's height and falling damage.

A goal the walk does not reach is blocked, with what stops her on the shortest walk taken with her limits aside: each
door and its Lockpick, each jump, drop and pack, and each lever door's levers with where they stand. That walk goes
over the trap plates she can take, each named with its cost; when it is cut only by plates no way round avoids, it is
taken over them, and each trap she cannot take is named with its numbers. When a door her walk does not open stops
that walk, the shortest walk round the door is explained the same way after it. When no single way on that walk stops
her, the route names where her own walk leaves it: the first of its rooms she does not reach, and why each way into it
is not hers there (a rule of her walk, a door, or the leg across the room before from where her walk came in, which a
plate's wall meets: her walk keeps one way into each room).
A leg whose landblock is a part of a larger map (the Lower Reservoir in the Reservoir's) walks that map from
the part's arrival. A goal no way of the map reaches at all is a gap of the maps
([dungeon-maps.md](dungeon-maps.md), "Open"). A jump up a wall or across a shaft (a `running-jump` or `standing-jump` way, found by the
maps' reach body) is walked by her body like any leg, and a leg out of a cell with no floor (a shaft's air) is not taken
(`TODO(maps-floorless-walks)`). A dungeon whose only ways in are summoned has a
map built from the summoned portal's destination ([dungeon-maps.md](dungeon-maps.md), "What a dungeon is"). A dungeon
with no map at all (`TODO(route-no-map)`) or a map with no rooms (`TODO(maps-empty-dungeon)`) is not known yet.

**The verdicts.** Each goal, travel and fight is one of `passes`, `passes with stops`, `not known yet` (a named TODO
stands in the way) or `blocked`; a leg takes the worst of its parts. The report ends with the highest portal level the
chains found need and the hardest lock on her walks. Level changes only the portal limits (her fight numbers do not
read it), so `-Level` what-ifs cost the route check only.

**The run.** It reuses the run's kills and packs. The kinds the legs fight that no map places are fought once into
`kills-route.json` beside the run's kills, and the mixed packs the route asks about are fought and merged into the
run's `packs.json`, up to three rounds. The report is `route.md` (and `route.json`) in
`level-<N>\route-<key>\` of her run.

## The cache

Everything is under `<repo>/cache/dungeon-fit/` of the main checkout, whichever worktree runs the command. It is
gitignored: the maps are dat-derived and never committed.

| Path | What it holds |
|---|---|
| `maps/<key>/` | the world's dungeon maps (about 600 MB); `maps/<key>.complete.json` beside it once built |
| `runs/<name>/<key>/` | one sheet's fight numbers: `sheet.json` (the sheet they are for), `run.json` (the simulator code, model and time, which `-Nearest` matches by), `kills.json`, `packs.json`, the logs. The game reads none of these files at run time: `tools\auto-ground.ps1` reads `kills.json` and `packs.json` offline, unless it is given `-Rating` |
| `runs/<name>/<key>/level-<N>/route-<route>/` | one route check at level N: `route.md`, `route.json`, `kills.json` (the run's with the route's kinds), `packs.txt`, the rounds' logs |
| `routes/<route>.json` | a route's leg list, written by hand from the quest's notes, for a quest with no file of its own yet |
| `runs/<name>/<key>/level-<N>/` | one ranking of them at level N: `sheet.json` (the sheet it was asked for), `spots/` (`spots.json`, `best-spots.json`, the best `-SvgTop` pictures with her spots drawn), `fit.md`, `fit.tsv`, `manifest.json` |
| `index.tsv` | one line a run: when, who, level, model, stand-ins, folder, the best open dungeon and its rate |
| `archive/` | earlier runs kept by hand, each with a README of what it found |
| `file-hashes.json` | the big inputs' SHA-256, by path, size and time |

A lock file keeps two runs from writing one folder at once. Two different sheets run side by side.

## The simulator's state guard

`rank` found that some creatures leave her changed after their sampled fights, and it only reported it
(`TODO(fight-sim-rank-her-drift)`). Two causes were seen: a debuff that outlived the sample, and a dispel. In
`rank --her Qwinnie --min-level 60` on 2026-11-22, ten creatures did this. The worst took her maximum health from 260
to 153, and every creature fought after it met the weakened her.

`kills` and `packs` now check her state after each creature. If it changed, she is restored afresh before the next
one. The kills file lists each restore under `her_restored`, and the report counts them. The creature that changed
her was itself fought with the change in force: that is the one figure the guard does not fix.

"Afresh" means as she was at the run's start. The simulator reads her rows from the shard once per process, and every
restore builds a new player from those same rows (`AceOffline.RestorePlayer`).

This matters for a character playing live, because ACE saves a player every 300 s. The first version re-read the
shard on each restore. On 2026-11-22, while Qwinnie's sprint 14 ran, that gave a slightly different her each time
(maximum mana 412 → 413). Her snapshot was also never updated after a restore, so the guard fired before every
creature after the first change.

The sheet, and so the cache key, is read at the start too, so a run's numbers are for her as saved at that moment.
For a live climber the key changes when her fight figures change: ranks, gear, a spell learned or a new buff. A
rebuff alone does not change it, because the sheet leaves out an enchantment's layer, caster and time.
The saved level and equipped instance IDs also enter the key. A portal quest alone does not change it.

## Open

- **The opener's distance:** dungeon-fit's `kills` runs at contact, so its decider opens as it would on a creature at
  her side; the live decider reads each target's distance and its measured rates ("Between kills"). The Armory's
  round was 290 kills an hour by the simulator's bolts-only kill and 250.9 live.
- **`TODO(dungeon-fit-pace-derived)`:** her seconds between kills are one live run's, for every dungeon and character
  ("Between kills").
- **`TODO(dungeon-fit-hold-live)`:** what a hold spot keeps of her time between kills is read from a run whose hold was
  report-only. A live run with `--fight-hold-spot=on` measures it.
- **`TODO(dungeon-fit-tour-fresh-packs)`:** a tour's stop is judged as a held spot is: each shot by the packs a tick
  brings back. She meets a stop's whole pack fresh each time she walks up to it, which the round does not judge.
- **`TODO(dungeon-fit-loot-walks)`:** a creature that does not reach her dies where it stands, and the walk to its
  corpse is in neither figure. In the Armory's run the tuskers died beside her: 7 loot walks, 12 s in all.
- **The round is not the bot's tour.** The bot walks a ground profile's tour by its own rules (the timed return, the
  walk worth). The round is the ranking's estimate of it. The Armory's holds 29 of the dungeon's 67 slots: with those
  her time is full, and one more stop adds walking and no kills an hour.
- **`TODO(dungeon-fit-pack-rounds)`:** after 10 rounds the ranking may still ask about packs that have no verdict.
  It then judges them by its share rule, and the run says how many: 13 for Qwinnie at level 80 on 2026-11-22.
- **Generator rows with no cell** stand where ACE puts them ([dungeon-maps.md](dungeon-maps.md), "Generators that make
  generators"); a scattered slot stands at the middle of its scatter. Maps built before that are made again with
  `-Refresh`.
- **A change outside the key's folders that alters a number is not seen.** Pass `-Refresh` after one.
- **A verdict near the bar is a 200-fight sample.** Every sample is seeded and drawn over 20 spawns
  ([fight-sim.md](fight-sim.md), "The samples"), so a rerun of the same sheet gives the same verdicts. Two builds meet
  the same spawns. A pack close to 1 in 100 is still judged on 200 fights; `fight-sim packs --healed-fights 2000` on its
  mix says where it really sits.
- **`TODO(maps-burst-mixes)`:** a pack with more than 64 mixes is judged only by the mixes no swap makes harder, which
  is an assumption. Past 64 of those, the shot is left out as not safe. The spots log counts both.
- **Routes (`-Route`):** `TODO(route-jumps)` (no dats), `TODO(route-long-walk)`, `TODO(route-no-map)`,
  `TODO(maps-empty-dungeon)`, `TODO(maps-floorless-pit)`, `TODO(maps-floorless-walks)`, `TODO(route-trap-plates)` (no trap facts),
  `TODO(route-trap-sheet)`, `TODO(route-trap-kind)`, `TODO(route-dispel-items)` (the sheet does not say which enchantments are an item's),
  `TODO(route-lever-above)` and `TODO(route-events)` are what a route cannot judge yet
  ("Routes").
- **`TODO(dungeon-fit-door-emotes)`:** the ranking opens a door by its lock, her key, her Lockpick and its linked
  levers and plates ("Doors"), not by an emote that unlocks it, and it does not time a lever door's reset.
- **Quest steps are not modelled.** A quest-gated dungeon is listed as shut, with the quest named. `-Quests` shows what
  it would pay; what the quest takes is a separate question.

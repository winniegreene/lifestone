# Dungeon maps

An M7 head start, built offline beside M6's live climb on branch `m7/maps`. The live bot reads none of its files; its two pack rules are shared with the live fight ("Open" below), and the rest of the wiring is listed there.

One converter turns every dungeon of the world into a file the bot can read, a picture of it, and its best places to fight from, ranked for a character. No dungeon is analysed by hand.

Everything it writes is derived from the retail dats and the pinned world SQL on the machine that runs it. It lives in `cache/dungeons/<run>/` and is never committed or published.

## Running it

```powershell
# From a checkout, with the .NET environment of CLAUDE.md set, at BelowNormal beside a live run
dotnet build src\Lifestone.WorldWalk\Lifestone.WorldWalk.csproj -c Release --disable-build-servers -o cache\dungeons-bin
dotnet cache\dungeons-bin\Lifestone.WorldWalk.dll maps --out=cache\dungeons\<run> --world-sql=<main checkout>\server\runtime\downloads\ace-world-v0.9.296\ACE-World-Database-v0.9.296.sql.zip --dat-dir=<main checkout>\client --ignore-climb=on
dotnet build tools\fight-sim\Lifestone.FightSim.csproj -c Release --disable-build-servers -o cache\fight-sim-bin
dotnet cache\fight-sim-bin\Lifestone.FightSim.dll kills --her <name> --wcid-list cache\dungeons\<run>\wcids.txt --kills-file cache\dungeons\kills-<name>.json
dotnet cache\dungeons-bin\Lifestone.WorldWalk.dll spots --out=cache\dungeons\<run> --kills=cache\dungeons\kills-<name>.json
dotnet cache\fight-sim-bin\Lifestone.FightSim.dll packs --her <name> --pack-list cache\dungeons\<run>\packs.txt --packs-file cache\dungeons\packs-<name>.json
dotnet cache\dungeons-bin\Lifestone.WorldWalk.dll spots --out=cache\dungeons\<run> --kills=cache\dungeons\kills-<name>.json --packs=cache\dungeons\packs-<name>.json
```

`tools\dungeon-fit.ps1` ([dungeon-fit.md](dungeon-fit.md)) runs these steps for one character's sheet, or a what-if
sheet, and caches each one:
- the packs are judged with her heals by default;
- `spots --spots-out=DIR` writes the ranking to the character's own folder and leaves the maps run as it is;
- a `quests` list in the kills file opens the quest-gated portals she holds.

The steps:

1. **`maps`** (world walk verb, Light mode) converts every dungeon:
   - it splits the world into dungeons;
   - it writes `<key>.json` and, for a dungeon with spawns, `<key>.svg`;
   - it writes `index.json` (the catalogue) and `wcids.txt` (every creature kind placed).

   `--landblocks=0105,5748` limits it to the dungeons arriving in those landblocks. A stopped run resumes by key.
2. **`fight-sim kills`** gives her numbers against each kind:
   - the rank's own evaluation: her fastest bolt, seconds a kill, death chance with one to six at once;
   - the experience a kill gives her;
   - her cast range with that bolt, and the bolt's speed;
   - her mana and health a kill, and her recovery on it (heals, regeneration, the stamina-to-mana dance);
   - the kind's death animation;
   - her Run and Jump skills.

   The options are named apart from `--out`, which `tools\fight-sim.ps1` cannot pass, so call the built tool directly.
3. **`spots`** ranks every map of the folder for her:
   - it writes each map back with its best spots, and draws its picture again;
   - it writes `spots.json`: every dungeon by its best spot's experience an hour, the ones whose ways in let her through first.

   It writes `packs.txt`: every pack her one-kind numbers do not cover (more than one kind, or more of one kind than six), each judged first, so one pass names them all.

   Run it again whenever her numbers change. No conversion is needed.
4. **`fight-sim packs`** fights each pack of `packs.txt` the packs file does not hold yet (`Commands.MixedDeathChance`), added to the packs file.
5. **`spots --packs`** ranks again, with each pack's own verdict. Steps 4 and 5 repeat until `packs.txt` names no pack the file lacks.

On this machine (2026-11-19, pinned SQL v0.9.296), the whole world converts in 2.7 minutes, the pits' 20,251 runs included:

| Measure | Count |
|---|---|
| dungeons | 832 (121 of more than one part) |
| written | 829 |
| failed | 3 (`TODO(maps-missing-arrival)`, below) |
| with spawns | 719 |
| spawn slots | 62,419; 25 stand in a reached cell other than their own (`stands_in`) |
| rooms | 259,128 |
| pit crossings measured | 5,196 directions: 1,200 jumps that land, 2,846 walked across, 1,150 no crossing (1,005 runs stopped at a slant or by something in the way, 119 with no run-up, 26 jumps that miss) |
| pits kept | 1,944, both ways crossed: in the maps, 616 jump ways and 1,828 ways walked across |
| drops found | 4,779 ways |
| fight-spot candidates | 148,797, in 714 dungeons |
| creature kinds placed | 2,577 |
| pressure plates | 862 in 115 parts: 827 doorways closed by their walls, 365 standing jumps over them, 2,765 legs in rooms walked round them (1,874 of them with no way round) |
| disk | 750 MB |

`kills` takes about a second a kind.

Ranked for `BSD Mage` at level 127 as last saved (the same day):

| Measure | Count |
|---|---|
| dungeons ranked | 829, none failed, 20 s a pass, 4 passes |
| with a spot that pays | 452 (393 before packs were the slots that reach her) |
| of them, ways in that let her through (level and quest gates) | 360 (320 before) |
| creature kinds read | 2,577; 565 cannot be attacked, 28 of those attack anyway |
| packs fought by the simulator | 43,882; the last pass named 3 new |
| best spots whose walk in goes round a pack she does not survive | 119 of 4,081 |
| the packs' fight time | 2.4 h for the last 25,841 |

Against the 17 hand-finished dungeon profiles (16 grounds, the den by both entries), the run holds every hand room and slot. The only hand rooms that are not map rooms are the Holtburg Redoubt's four gallery cells (its profile's `galleries`: their walkway floor belongs to the rooms below). Every ground has best spots. None stands in a hand no-go cell. The den's 4 of 10 hit kinds its hand file avoids, and the Burrow's 6 of 10 stand in its keep-out cells; both hand files were set for a lower level. Her walks in, routed by the spawns, cross a hand no-go cell for 3 of each den's 10 (0x01050244, a Virindi outlier's cell whose pack she survives) and for one in the Abode (the exit portal's room, passed 7.5 m from the portal).

## What a dungeon is

The dats file rooms by landblock, but a landblock is not a dungeon:

- No doorway in the dats joins one landblock's rooms to another's. That holds in all 3,409 landblocks with rooms (the world walk's rooms run).
- Many landblocks hold separate groups of rooms.

`DungeonSplit` therefore starts from where portals put a player:

1. Every portal destination in a room (an EnvCell, `LandDefs.IsEnvCell`) starts a part. A part is reached over the room graph's ways, the pits the converter finds, and the drops it finds by the body's physics. Ways need not run both ways (a drop), so two destinations whose reaches meet make one part. A part is the cells it reaches over the room graph's own ways (`RoomGraph.Edges`), joined with every other destination those cells hold.
2. A part whose every portal in comes from inside one other part belongs to that part's dungeon. Every other part starts a dungeon of its own.
3. The key is the entry name's slug and the arrival's landblock (`tusker-burrow-5748`).
4. **Summoned ways in.** A portal weenie with a destination that no landblock_instance row places, named as a weenie's LinkedPortalOneDID or LinkedPortalTwoDID (PropertyDataId 31 and 48), opens only when that weenie casts a summon spell of link 1 or 2 (ACE `WorldObject_Magic.HandleCastSpell_PortalSummon`, `SummonPortal`). Its destination starts a part after every placed portal's, and only where no placed portal's part reaches. Such a part is a dungeon of its own, and its entries carry `summoned_by` (the linking weenies), with no guid and no cell. The ranking counts a dungeon whose every way in is summoned as closed. The world has 76 such portals into a room (a read-only SELECT of ace_world on 2026-11-27: portal weenies in `weenie_properties_d_i_d` types 31 and 48, with a room destination and no `landblock_instance` row). Aerfalle Keep is one: 7417, linked by the Relic Watchman 7372, cast on his death as spell 1637 (link 1), lands at 0x01F50229 (cache/m6/lady-aerfalle/notes.md, step 0b). A teleport an NPC casts is a summoned way in too (`MapWorld.CastArrivals`): a spell whose spell table row puts her in a room, cast by a CastSpell 14 or CastSpellInstant 19 emote action; its entry carries `spell` and `summoned_by` (the casters) and no portal weenie (wcid 0). The world has 333 such spells, cast by 290 weenies (a read-only SELECT of ace_world on 2026-11-28: `spell` rows with a room position joined to those emote actions). The Temple of Forgetfulness is one: spell 2940 Entering the Temple, cast by its Guardian 22754, lands at 0x5D48017F; its map `entering-the-temple-5d48` holds the drop's part and the wardens' part beyond the Inner Sanctum.

**Arrivals.** A portal's row names a cell and a point, and the body is placed by the client's sliding placement and falls till it rests (`RoomDrops.Arrival`). Where that is another cell, the map holds an `arrival` way from the named cell to it, with the fall's height when it is more than a step. Two rows need it: the Tenkarrdun Foundry Portal 7488 names 0x0116042F, a cell of no floor, while its point (71.28, -114, -5.995) stands the body in 0x01160433; the Aerlinthe Lower Reservoir Portal 7508 names the floorless chute 0x02ED01B5, which drops the body 12 m into 0x02ED01B0. Both maps held no rooms before (`TODO(maps-empty-dungeon)`).

## The file

`DungeonMap`, JSON version 3 (`DungeonMapJson`), snake_case, points as `[x, y, z]` to the millimetre, landblock-local:

| Section | What it holds | From |
|---|---|---|
| `header` | key, name, version, arrival cell and point, doorway lean, world SQL, who the spots were ranked for | the split, the ranking |
| `best_spots` | up to ten, one a room, best first: cell, point, the slots she hits, the slots that notice her, whether she survives, XP an hour, a reason, her walk in (its rooms and metres) | `SpotRanking` |
| `parts`, `storeys`, `rooms` | each room's floors, area, middle, standing place, visible cells, ledge | `DungeonMapBuilder.Layout`, `RoomStanding` |
| `ways`, `closed` | every way between the reached cells, rooms or the floorless cells a way passes through (doorway, floor crossing, stair, paired door, static run, jump, drop, step, an arrival's landing, standing jump over a plate), with its points, length, opening width and the slots that notice her where it puts her; every portal the graph does not walk, with the cause (a plate's among them), and every way a body does not walk (cause `collision`) | `RoomGraph.Edges`, `RoomGraph.ClosedCause`, `RoomWayCheck`, `CellRoutePlanner.OpeningWidth`, `SpotFacts` |
| `entries`, `exits`, `inner` | the portals in (with level gate and quest, and `summoned_by` for a way in placed nowhere), out, and between parts (with the slots that notice her where an inner one puts her); `arrival_wakes`, those where the arrival puts her | `MapWorld`, `SpotFacts` |
| `generators`, `slots` | each generator's delay, tick and cap (MaxGeneratedObjects); each slot's kind, level, point, own delay, Probability, and the slots it alerts | `GroundDraft.World` (with points), `SpotFacts` |
| `candidates` | the places a fight could be stood at, with their facts, the longest jump on the walk in and the packs that walk meets | `SpotFacts` |
| `objects` | doors, levers, pressure plates and hot spots, with their links, Setup and scale; a lever on a floor whose polygons a cell outside the map holds, with the map's cell she stands in to pull it (`stands_in`) | `MapWorld.ObjectsIn`, `DungeonMapBuilder.LeversStandingIn` |
| `notes` | what the draft could not settle, each a named TODO | `GroundDraft.World` |

## The rules it applies

Each rule is ACE @95ef426d's, cited by file under `Source/ACE.Server`, or the client's own physics; the converter's own settings are named in the code as such.

- **Pits.** A floorless cell between two rooms whose doorways onto it stand at one height is a pit a running jump crosses (`PitFinder`): brinks at the doorways' sills, the gap brink to brink, the run-up and landing laid as the Tusker Abode's hand-measured jump lays them. A jump whose line a body-wide sphere cannot sweep at 1 m over the sill is none.

  Each pit's need is measured by the runner's own jump, both ways (`RoomJumps`):
  - a body lined up at the run-up (Run 103, the Abode measurement's) runs for the brink;
  - the edge slide holds it there, and it lets go with a full bar;
  - the jump lands when the body comes to rest on the far floor, past its brink.

  The run-up is 4 m back, then 2.5, 1.5 and 0.8 m where no body stands that far back or its run stops short; the jump's speed is the run's state, not its length. The run-up that worked is the pit's, for the runner to line up at. The Jump skill rises from just short of the gap in 0.25 m flights until a jump lands, then narrows to one skill point. The need is that shortest landing flight on level ground plus the Abode's 0.69 m margin, the longer of the two ways. A pit that does not land both ways is no jump.

  A body that runs on past the brink without leaving the ground and reaches the far floor walks across. The cell is floorless only to the room graph, because its floor belongs to another cell (a walkway, a bridge, a rim round a shaft). Such a crossing is kept with need 0.

  On the Abode the shortest landing is 9.78 m both ways, between the hand runner's miss at 9.70 m (Jump 120) and its landing at 10.06 m (Jump 130), so the need is 10.47 m. Its lower level's 4-doorway shaft is jumped straight across (9.78 m and 10.06 m) and walked corner to corner, round its rim.
- **Where a creature stands.** A creature's row can name the cell that holds its floor's polygons while a body on that floor is in the cell above, or a pit's cell whose lip it stands on. Such a slot keeps its cell, and records the reached cell it stands in (`stands_in`): where the client's physics places a body at its point, at its height, else the room whose lip it stands on. Examples are the Holtburg Redoubt's walkway Skulker (in 0x01630178, standing in 0x0163019A) and the Tusker Holding's Rampager on the pit's east lip (standing in 0x5B4802B9).
- **Generators that make generators** (`GroundDraft.World`, `GroundDraft.SpawnAt`). A placed generator's profile row can make another generator, which ACE places where the row says (`GeneratorProfile.Spawn`) and which then runs its own profiles from there.
  - **Where.** A Specific row with a cell of its own puts it there. One with no cell puts it at the generator's point plus the row's origin turned by the generator's rotation (`use_generator_rotation_offset`, on in the bundled shard), and a Relative generator (PropertyInt 100) turns it too. A Scatter row puts it round the generator (`Spawn_Scatter`): from the generator's point, plus the row's origin unturned when the row names no cell, ACE draws x and y each evenly within the generator's GeneratorRadius (PropertyFloat 43; `PhysicsObj.SetScatterPositionInternal`). Its slots stand at that middle and are marked scattered with the radius (`DraftSlot.ScatterRadius`), summed down a chain of scattered generators. Any other row puts it at the generator. A placed generator's own rows follow the same rule (`GroundDraftScatterTests`). Of the dungeons' unlinked creature rows with no cell, 10,848 stand at the generator, 2,393 at a turned offset and 16,960 are scattered, at a mean radius of 3.5 m and at most 25 m; the Black Spear Temple's ruschk scatter 1 m (read-only SELECTs of ace_world, 2026-12-10). A row naming a cell of another landblock fails in ACE (`VerifyLandblock`) and is named.
  - **When it regenerates.** With a RegenerationInterval (PropertyFloat 41) the made generator regenerates on its own tick, as a placed one does, so it is drafted as a generator of its own: its own delay, tick and cap (MaxGeneratedObjects), with an id of 0xE0000000 plus its order (it has no landblock_instance guid). Its creatures are its slots, and a made generator that is itself a creature is its maker's slot, as a linked one is.
  - **When it does not.** Without one ACE never regenerates it (`WorldObject_Tick.InitializeHeartbeats`), and `WorldObject_Generators.StartGenerator` spawns nothing for it unless it is a container that is no creature or has a GeneratorEvent. Its creatures come only when it is activated or an emote makes it, so it is left out and named (`TODO(ground-draft-nested-idle)`). The Empyrean Facility's 48 wisp controllers (70115 and its like, under 12 Mana Fields in 0x8904) are such: no Shivering Crystalline Wisp 42670 stands there for the maps.
  - **When its maker picks.** ACE fills a row of Probability -1 whenever the maker is under its MaxGeneratedObjects, and picks among the other rows at random (`WorldObject_Generators.SelectAProfile`). The maps model a random pick of creatures (`MapSlot.Random`) but not of whole generators, so a made generator is drafted only when it always stands: its row is no pick, and the maker's always-filled rows fit its cap. Any other is named and left out (`TODO(ground-draft-nested-pick)`). The Eastern Catacombs' Upper Generator 87292 keeps 1 at once and picks one of three generators (Probability 0.5, 0.75, 1); drafting all three had raised the map's slots from 226 to 2,021.
  - Chains are followed 4 deep (the converter's own setting); a deeper one, or one that turns back on itself, is named (`TODO(ground-draft-nested-deep)`).
  - Of the world's 527 generators made by placed ones, 306 make creatures and regenerate (read-only SELECTs of ace_world on 2026-11-30). The Trial of the Heart gains two copies of 36650, each with a Virindi Desecrator and a Virindi Consul (`GroundDraftNestedTests`).
- **Empty maps.** A part whose arrival reaches no room holds a note that says what the arrival cell is to the room graph: its floor polygons, each portal with the cause the graph does not walk it, and where the arrival puts a body (`DungeonMapBuilder.EmptyPartNote`, `TODO(maps-empty-dungeon)`). The Empyrean Facility's Upper and Middle Levels and the Callous Heart's three wings are such ("Open").
- **Drops.** A body stepped past a doorway the graph does not walk falls under the client's own gravity (`RoomDrops`); where it rests, lower by more than a step, is a way one way only. Landings farther out count when a body walking off at walk speed (3.12 m/s) carries that far during the fall. On the Abode the east brink drops 18 m to the shaft's floor and 12 m to the bridge level that holds the exit.
  - The step starts 0.7 m inside the doorway, or 0.25 m inside where 0.7 m lies past the cell: the Aerlinthe Reservoir's doorway cell 0x02EE0103 is 0.5 m deep, and its 6 m drop into the Lower Reservoir Portal's room 0x02EE0101 was missed before.
  - A cell with no floor polygons of its own is stepped off where a body placed at the doorway, or 2, 4 or 6 m back, settles on ground within a step of the sill (a walkway's static, the cell below's polygons). Tenkarrdun Foundry's trap corridor 0x0116018E stands a body back from its south doorway, and its step falls 5.9 m into the hall 0x0116012A.
  - A plain step that stands the body on ground in the next cell at the sill's height is a `step` way: a doorway the graph does not walk because that floor is not the next cell's own. Across the opening the plain step is tried at four more places, as a way's body check tries a doorway.
  - The distances are the converter's own settings.
- **A way is confirmed by a body.** The room graph joins two rooms from their portal's shape and their floors, so it can hold a doorway the collision walls off. Every doorway, floor crossing, stair, paired door and static run of the graph is walked when the map is built (`RoomWayCheck`, `DatSpotWorld.WalksOf`). A jump and a drop were found by a body already.
  - **The stepped body.** A body is placed at the way's first point, stepped back 0.8 m over the ground it finds, and stepped along the way in 0.25 m steps by the walking body's own transition. It must come within 0.35 m of the way's far point, on the ground. A second try starts at the first point itself. A doorway is tried at its middle and at four more places across its opening.
  - **The sweep.** Where every try is stopped, a sphere as wide as the body is swept along the same lines 1.18 m over them.
  - **Closed.** A way is closed when both checks stop the body and its way back is stopped too, or the graph has no way back. It leaves the map's `ways` and is listed in `closed` with the cause `collision`, and the map's `notes` name it. The rooms past it stay in the map; no walk reaches them by it.
  - **Left open.** A way stopped in one direction only, a way where the sweep passes, and a way no body could be placed before stay as the room graph has them. A wall across an opening stops a body from both sides; a level doorway stopped one way only is the check's doubt, not a wall.
  - The distances are the check's own settings, not game facts.

  The whole world on 2026-11-27 (the maps verb's own line): 570,626 ways walked; 138 closed in 29 dungeons (69 doorways); 90 stopped one way only, 101 where the sweep passes and 2,563 with no body placed, all left open. The run lists the closed ways in `ways-closed.tsv` and every stopped one in `ways-stopped.tsv`. It took 3.2 minutes before the check and 3.1 with it.
- **Levers.** A lever's row may name the cell that holds the polygons of the floor it stands on, while a body on that floor is in the cell above, as a slot's may (`MapSlot.StandsIn`). A lever in a cell next to a part (a portal into it), where a body placed at its point stands in a cell of the part within the step-up, is one of the part's objects with that cell as `stands_in` (`DungeonMapBuilder.StandsInOf`, `DatSpotWorld.BodyCellOf`); the route walks to it there (`MapObject.WalkCell`). Tenkarrdun Foundry's levers 0x701160F4 and 0x701160F5 stand at z -60 in 0x011601E0, the top piece of the hall 0x011601E2's room shape: it holds the walkway's floor at -60, joins the walkway cells 0x01160242 and 0x01160244 by flat portals only, and the room graph walks nothing into it. A body at either lever stands in 0x01160244, which the arrival reaches (`FoundryLeverCellDatTests`).
- **Kept clear.** A spot keeps clear of a portal by the walks' own clearance (`PortalKeepOff.ClearanceMetres`, 3.14 m), and of a pressure plate or a hot spot by its Setup's footprint and her body's radius (`PlateKeepOff`).
- **Pressure plates.** A plate fires its trap on the server's sweep of her body (`PressurePlate.OnCollideObject`, PressurePlate.cs:52-94), so the ways are the runner's plan's with each plate a wall (`RoomGraph.PlateList`, `PlateKeepOff`: its Setup's footprint, her radius and her stop at her run).
  - A doorway takes the plan's first crossing no wall meets, or the first beside it. A doorway whose every crossing meets one is closed (cause `wall`), and so is such a paired door.
  - The plates' standing jumps (`PlateJumps.Derive`: the arc under the rooms' ceilings) are ways of their own (`plate-jump`), each with the flight it needs.
  - The walls and the jumps are worked out for one body: Run 103, the pits' trial run, and Jump 178, the climber at level 47 with the buff bot's level VII set that proved the Tusker Holding's jumps (`DungeonMapBuilder.PlateBodyRunSkill`, `PlateBodyJumpSkill`).
  - A leg inside a room that a straight step would take through a wall is the plan's own walk round it (`RoomGraph.RoomLegMetres`), or no walk when every way round meets one; the map lists those legs (`legs`).
  - A plate's shape is the one ACE collides her with, read by the live walls' own reader (`PlateKeepOff.ShapeOf`): its Setup's (the world SQL's `weenie_properties_d_i_d` type 1) physics BSP when the Setup has one, else its spheres (`PhysicsObj.FindObjCollisions`, PhysicsObj.cs:412-447), at the plate's scale. For the Tusker Holding's Tusker's Friend (weenie 22719, Setup 0x02000450) that is a flat box 2.258 m square and 7 cm high: footprint 1.596 m (its half-diagonal, whatever the plate's heading), top 0.08 m. The Setup's 1.125 m sphere is never tested. The spots keep clear of the same shape (`DatSpotWorld.FootprintOf`).
  - A hot spot is no wall: it hurts while she stands in it (`TODO(maps-hotspot-ways)`).
- **A clear line.**
  - The slot is within the cast range's cap: `FightScenario.MaxRange`, ACE's `MaxRadarRange_Outdoors`, which `Player.VerifySpellRange` (WorldObjects/Player_Magic.cs:481-506) applies indoors too.
  - Each cell lists the other as visible, in either direction.
  - A bolt swept from ACE's launch point flies clear (`PhysicsShotCheck.Sweep`; `CalculatePreOffset`, WorldObject_Magic.cs:1528-1600), using the widest of the bolts the fight casts.
- **Noticed.** A creature notices her standing there (`Player.CheckMonsters`, WorldObjects/Player_Monster.cs:17-31) when:
  - its cell and hers are visible either way;
  - it is within its own VisualAwarenessRange (else 18 m, Monster_Awareness.cs:377) times `mob_awareness_range`, by ACE's cylinder distance (Physics/Common/Position.cs `CylinderDistance`);
  - no Tolerance bit keeps it idle.

  The bestiary answers each kind's ranges, types and tolerance (`Bestiary.Alerting`).
- **Alerts.** A woken creature wakes its friends, one hop (`AlertFriendly`, Monster_Awareness.cs:441-495). A friend is:
  - in the waker's own cell's visible set;
  - of the same CreatureType, or of the waker's FriendType;
  - within the friend's own hearing range.
- **Respawn.** A killed slot is free once its death animation has played (Creature_Death.cs:94-136: the motion table's Ready to Dead) and its own delay has passed (`GeneratorProfile.IsAvailable` is strictly later, Entity/GeneratorProfile.cs:106-125). It comes back at its generator's next RegenerationInterval tick (WorldObjects/WorldObject_Tick.cs:40-85). So one kill takes `R x (floor((k + a + d) / R) + 1)` seconds, where R is the tick, k is her seconds a kill plus the bolt's flight, a the death animation, and d the delay.
- **What a generator allows.**
  - A generator with no tick brings nothing back on a timer.
  - A generator keeps at most its MaxGeneratedObjects standing.
  - A generator of random rows (a Probability other than -1) fills one pick a tick (`SelectAProfile`, WorldObject_Generators.cs:108-178), shared by its rows' own Probabilities.

  Its slots' kills are cut to that.
- **Reaches her.** A woken creature is in a pack only when it reaches her (the owner, 2026-11-21: the packs as they really reach her).
  - ACE chases straight at the target (`PhysicsObj.MoveToObject`, Monster_Navigation.cs:60-130). It gives up past `MaxChaseRange`, 96 m (lines 21 and 244-248), and cancels a move that makes no progress (lines 249-250).
  - So a creature reaches her when its body's sphere, swept straight from its feet to where it touches her, meets no wall, floor, static or door (`DatSpotWorld.Chases`, by the bolts' own transition).
  - A straight sweep climbs no step, so one that would step up a stair on the line counts as not reaching her.
  - A kind that attacks from where it stands reaches her where its line to her is clear (ACE turns a ranged or in-range caster to its target: `Monster_Navigation.StartTurn`). Such a kind throws its weapon, wields a launcher, has a spell book, or has a ranged attack in a ground profile.
  - A body that does not load counts as reaching her.
  - The map keeps, at each candidate, way, portal and the arrival, the slots that reach her of those she could meet there (`reaches`).
  - **The walk** (`--pack-reach=rooms` on the spots verb; `line`, the straight chase alone, is the default). A stalled chase is not the end of it: ACE starts it again on the creature's next tick (`StartTurn` once `IsMoving` is false, Monster_Tick.cs:130-131), and gives up only at `MaxChaseRange`. With `rooms`, the ranking (`SpotRanking.PackOf`) also counts a woken or called creature whose room a walk over the map's ways joins to hers (no jump, a drop only downward, no way a door shuts) and that stands within 96 m of her. Each spot's reason prints the pack where she stands by both rules. Neither matches the live record (F-1196): at the cells of the live peaks the line counts 1 to 3 and the rooms 17 to 30, where at most 6 swung at her within 5 s.
- **Safe.** The pack a shot brings is what notices her, the target, and their friends that can see her room (an alerted creature that cannot see its target goes home: Monster_Awareness.cs:143-150), of them the ones that reach her.
  - **Fresh and held.** Her first stand at a spot and each entry of her walk in meet a fresh pack: all of it at once.
  - **One tick brings back what she killed in one tick.** While she holds the spot, a slot she kills comes back on its generator's first tick past its delay (the respawn rule below). So the ones she kills within one tick come back together, and no more than that: the count of the pack's quickest kills that fit in the tick, and the one that spills past it.
  - A larger pack a shot brings is judged as every mix of that many by kind, the target always one of them. She must
    survive each mix, because any of them can come back together (`PackTick.Bursts`).
    - Up to 64 mixes (`PackTick.MostMixes`) every one is judged.
    - Past that, only the mixes no swap toward a kind at least as hard makes harder. "At least as hard" means a one-kind
      death figure at least as high at every count, and treating such a swap as never making a mix easier is an
      assumption.
    - Past 64 of those, the shot is left out as not safe (`TODO(maps-burst-mixes)`). The spots verb prints how many
      shots each way judged.
    - Until 2026-11-22 the rule judged only the one mix of the hardest kinds by each kind's own death chance. That
      missed harder mixes. At the Colossus Foundry it judged Shadow + Shadow + Virindi statues, which she survives, when
      Grievver + Shadow + Virindi (1.5% deaths) could come (docs/session.md section 179).
  - **Who fights.** A kind ACE does not let be attacked never fights, unless it has a TargetingTactic: ACE wakes that one anyway (`Creature.AlertMonster`, Creature_Combat.cs:1129-1132). She cannot kill it, so no pack with it is safe. A kind the simulator has no numbers for is never judged safe.
  - **One kind, up to six.** She survives the pack when, kind by kind, its count over the most of that kind she survives at once sums to one or less. "Survives at once" is the fight simulator's death chance at or under the rank's bar of 0.005.
  - **Mixed packs and larger ones.** A pack of more than one kind, or of more than six of one, is judged by the simulator's own fight when its verdict was read (`--packs`). Until then, a mixed pack falls back on the share rule, a larger one is not safe, and either is written to `packs.txt`.
  - **The walk in, routed by the spawns.** No hand list says where she may walk. Her walk in is the shortest from the arrival over the ways she can take (`SpotRanking`'s walk, over the map's own walk measure). A way is hers when:
    - its jump is one her flight clears (her Run and Jump, `JumpReach`);
    - its drop does less falling damage than her maximum health (`SpotRanking.FallDamage`, `FallingDamage.FromHeight`: ACE's `Player.HandleFallingDamage` at Player_Move.cs:247-276, before her resistances: 0 at 12 m, 23.5 at 18 m, 143.8 at 60 m);
    - the pack that notices her where it puts her, with the friends they alert, is one she survives (the rule above; a pack with a kind she cannot attack that fights anyway never is);

    The arrival's own pack must be one she survives too. A spot that walk does not reach scores nothing, and says what stops the shortest walk in. A spot reached by a longer walk round a pack says how much longer. Each ranked spot keeps its walk's rooms (`route`) for the runner.
  - **Every shot in line.** The fight shoots whatever target is in a clear line. A place where a bolt at one target in line brings a pack she is not judged to survive therefore scores nothing ("unsafe to fight from"). A target is a kind she wins against alone within the bar (`SpotRanking.IsTarget`); the fight leaves any other kind in line alone, as a ground's avoid role does.
- **Best.** A spot's score is the experience an hour of the safe hits. Each kill costs her its casting, the rest to get its mana and health back (the simulator's recovery), and her seconds between kills where she stands ([dungeon-fit.md](dungeon-fit.md), "Between kills"). When her hour is full, the kills that pay most a second of her time go first. The dungeon's walked round is worked out beside its best spot ([dungeon-fit.md](dungeon-fit.md), "The tour"). Ties go to:
  1. fewer noticing her;
  2. the narrowest way into the room;
  3. the shorter walk in.

  The walk out is measured over the ways run backwards, so a drop counts the way it is walked.

## The picture

`DungeonMapPicture` draws one SVG a dungeon, with one panel a storey, north up. It shows:

- floors and ways;
- a jump over a pit (orange, dashed) and a drop (dark red, dashed) on one storey, each naming the flight it needs or its height;
- a letter at both ends of a way between storeys, a drop's height in its name;
- closed portals;
- doors, levers, plates and hot spots;
- the way in (green), out (red) and within (blue);
- every spawn as a dot coloured by kind, with one label a generator and kind (count, name, level, time to return);
- a spawn whose cell is no room of the map (a walkway, a pit's lip, a bridge's cell, a cell past a closed way) as a ring, in the panel of the cell it stands in or else the nearest room's; its hover names its cell;
- the best spots, numbered.

Spot 1's lines and rings are always drawn. Any spot's show on hover, and every mark names itself on hover. A label with no free place is numbered into the panel's legend.

## The walk on the picture

`DungeonMapPicture.Svg(map, walk)` draws a ground's walk (`MapWalk`, built by `GroundWalkPicture.Of` from the profile and its room
graphs) over its dungeon's picture:

- the tour in purple: the profile's tour list in order from the arrival, each leg the route the runner is given
  (`RoomGraph.Plan`), with an arrowhead and a numbered ring where it ends; the last stop back to the first is dotted;
- the walk from the arrival to each hold spot in teal (`H`), and to the exit in red (`X`), both dashed;
- a stop with no walk to it as a filled ring, and named under the title;
- the no-go cells hatched, and the avoid boxes in the panel of the storey they lie in.

The line under the title gives the tour's stops, the metres in from the arrival (the first leg, which no later round walks), the
metres of a round (the other legs and the last stop back to the first), each hold spot or `no hold spot`, the walk out, and the
counts of no-go cells and avoid boxes.

A leg is the planned route, not a body's track, and its order is the list's: in the game the fight's own tour rests a stop whose
slots are dead. A leg that changes storey is drawn to the middle of that step in both panels.

**A generated ground** (docs/session.md section 217) is drawn the same way from its profile as the walk proof left it, with what
its pack rule cut (`MapWalk.Cuts`):

- a tour cell the rule cut is barred in grey over its floors, one mark a cell, and its hover gives the generator's reason. A cut
  cell is one she does not stop in; a no-go cell is one no leg enters, and stays hatched in red. A cut cell a tour leg still
  walks through says so in its hover, and the line under the title counts them;
- the ranked hold spot the rule dropped is a struck `H` where it stood, with its reason, and the line says `no hold spot (the
  ranked one was cut: the struck H)`;
- a cut cell that is no room of the map is named under the title.

The cuts are data, not read from the notes: `AutoGround.Generate` returns them (`AutoGroundResult.Cuts`), the generator writes
them to `<ground key>.cuts.json` beside the profile (`GeneratedGrounds.CutsJson`), and the picture reads that file. When a cut
cell is still a tour stop or a hold spot of the profile, the file is another profile's: no cut is drawn and the picture says so.
`tools\auto-ground.ps1` draws `<ground key>.svg` beside the profile as its last step, on the map its dungeon-fit run ranked.

The `tours` verb of the world walk draws every dungeon ground of the catalogue, one `<ground key>.svg` each:

```
dotnet Lifestone.WorldWalk.dll tours --out=<a maps run's folder> --tours-out=cache\dungeon-tours --kills=<her fight-sim kills file>
```

With `--tours-ground=PATH` it draws generated grounds in place of the catalogue's: a profile file, one ground's folder, or a
folder of them (the layout `--autopilot-grounds-dir` reads). Each picture goes beside its profile, or to `--tours-out` when that
is given, and the run says for each ground whether its proof stands. A profile the catalogue's loader refuses is named and not
drawn.

```
dotnet Lifestone.WorldWalk.dll tours --out=<the maps run's folder> --tours-ground=cache\auto-ground\<character>\<cache key> --kills=<her fight-sim kills file>
```

It reads the maps run and writes nothing there. `--kills` gives her Run and Jump skills, which decide the jumps that are a way;
without it every pit's jump is taken as made and no jump over a plate is, and the picture says so. Drawn for Qwinnie at level 68
(Run 334, Jump 301, her dungeon-fit run's `kills.json`): 17 of the 18 grounds have every tour stop reached. The Tusker Abode has no
walk from the arrival to its exit (past the 12 m drop, as "Checks" says). In the Tusker Holding 78 of 83 stops have no walk, nor has
the exit: 4 jumps over its plates are a way at her skills, where 11 are at Run 103 and Jump 178 (`DungeonMapProfileTests`' body), with
which 4 stops are not reached. Both counts are the tours run's own lines. A faster body with a longer flight loses plate jumps by
`PlateJumps.Over`'s rules (the arc under the ceilings, the floor past the landing for her stop); which rule drops each of the 7 is
not known yet, and a jump from a walk or at a lower bar is not built.

## Checks

| Check | Result |
|---|---|
| Rooms bench (world walk `rooms` on 77 fixed landblocks) after moving the standing places into the library | identical to master |
| The den's layout | 567 rooms in six storeys, as its profile's draft counts |
| The 17 dungeon profiles (`DungeonMapProfileTests`, Exhaustive) | every generator, slot and exit of each profile is the map's, every slot reached (two by where they stand); all 17 pass |
| The hand walks' routes (`DungeonMapProfileTests`' route check, Exhaustive) | the legs the bot walks today (the arrival to each slot's cell and back, each profile's tour list in order, the walk to the exit), routed on the bot's own room graph for the profile (its cells, no-go cells, jumps and plates, with a buffed body's flight) and on the map's ways: 3,364 legs; every leg the bot routes, the map routes too, and within the profile's cells. Of 2,864 legs the runner plans, the map's walk is within 10% of the plan's metres on all but 21. Those 21 are the Redoubt's walkway, which the map drops 6 m off (8); the Holding's and the Abode's 0x...037D, where the plan is 6 m shorter by other rooms; and short legs that the two measure differently by 2 to 5 m. Before the plates were walls of the map's ways, 12 more Holding legs walked through 0x5B480369 over a plate's doorway, up to a third shorter than the plan. Four more Holding legs end on a plate, which the plan rightly refuses. The Holding's legs are routed with the live walls' plate shape on both sides. The map reaches 319 legs the bot's graph does not: slots in no-go cells (the dens, the Temples), and rooms past one-way drops (Crater Caves 6 m, the Abode and the Holding 12 m) with no walk back. The Abode's and the Holding's exit portals stand past that 12 m drop, which the profiles' walk home does not reach. |
| The plates (`MapPlatesDatTests`) | the maps read a plate's shape as the live walls do (the Holding's: 1.596 m, top 0.08 m; a plate at 1.75 times the scale reaches 1.75 times as far); the map's graph of the Tusker Holding finds the fight's 11 standing jumps and 2 more; the Holding's map holds 13 as ways |
| The packs as they reach her (`SpotRankingRulesTests`, the live logs) | a creature that cannot reach her is in no pack; ten that alert each other come back three at a time at 30 s a kill on a 60 s tick, six at 12 s. Against the live logs (cache/m7/maps/live-vs-sim.md): Qwinnie at levels 53 to 64 never had more than 5 attacking at once in about 25,000 hits in the Quarters, the Armory and the Barracks. The maps' fresh packs there that reach her: median 2, 90th percentile 4 to 5, most 5 to 9; those that only notice her: median 9 to 15, most 20 to 38. With her kills (13 to 14 s) on the dungeons' one 60 s generator, at most 5 come back on a tick. Ranked for her at level 64: the Quarters' best spot 3.9 M XP an hour with a largest pack of 5 (live about 4 M, 5); the Armory's 11.2 M with 4 (live about 10 M at level 60, 5); the Barracks' 3.3 M with 4 (live 3.8 to 6.1 M, 5); the Holding's 8.0 M with 2 to 3 (not fought) |
| The walk in, by the spawns (`SpotRankingRulesTests`) | a walk goes round a pack she does not survive, through one she does; an arrival pack she does not survive keeps every spot out; a leg in a room across a wall is walked round or not at all |
| The Abode's pit (`PitsAndDropsDatTests`) | found with the hand's 10 m gap; the runner's jump lands between the hand's samples both ways; need 10.47 m |
| The Burrow (`SpotFactsBurrowTests`, Exhaustive) | beside the hand-chosen stand, the converter finds unnoticed places with a clear line to the tusk carrier |
| A way walked by a body (`RoomWayCheckDatTests`) | the Colossus Foundry's doorway between 0x54570197 and 0x54570198 is closed both ways and no other way of its landblock is; no way is closed in the nine landblocks of the dungeons the bot hunts (the den, the Redoubt, Crater Caves and the six tusker dungeons); a layout leaves the closed way out and lists it |
| Ranking arithmetic | `SpotRankingTests`: the return times, the packs, the caps, a place with an unsafe shot in line, her seconds between kills, and the round over two rooms |
| The picture, a ground's walk on it and a generated ground's cuts | `DungeonMapPictureTests`; the walk of a profile and the cuts that contradict it, `GroundWalkPictureDatTests` |


## Open

- **The two pack rules, live (M6, docs/session.md section 155):** reach and the tick are `PackReach` and `PackTick` (Maps/PackRules.cs), called by the maps and by the live fight, which works them out as she plays on the client's own physics world (report-only: `pack: live read`). Read from the files, the maps' packs undercount the live ones (the Armory: 4 at its ranked spots, 6 live), because her fight walks meet groups that built up out of her sight all at once (section 155).
- **Wiring into the bot, when M7 opens:**
  - a runtime loader, so the bot plans from the file instead of rebuilding the room graph at a ground's first plan;
  - the ranking re-checked with her live numbers, report-only for one live gate first;
  - `GroundTour`'s hold and `FightWalk`'s goal taking the chosen spot's point;
  - GroundDraft writing the layout (tour, no-go, hold spots) from the file.
- **The jump's arc.** Each pit is measured with Run 103 and the Jump skill raised. A body whose Run and Jump make the same level-ground flight with a higher, slower arc could meet a ceiling the measured arc clears. The need is stated as a level-ground flight, as `JumpReach` gives hers.
- **The plate shape, corrected (closes `TODO(maps-plate-setup)`).** Commit N said the Tusker's Friend plate fires on a 2.25 m ball. That was wrong: its Setup 0x02000450 has a physics BSP, and ACE tests a body against the BSP, a flat box 2.26 m square and 7 cm high, never against the Setup's sphere (`PhysicsObj.FindObjCollisions`, PhysicsObj.cs:412-447). The Setup itself was right: the hand profile's Setup 0x02000550 belongs to the SQL's short frost swords alone. The live fix (branch `m6/plate-setup`, cherry-picked here) reads the shape with `PlateKeepOff.ShapeOf`, and the maps read it the same way. With the box, the Holding's map holds 13 standing jumps over its plates.
- **`TODO(maps-way-physics)`:** the maps close a way only when a body is stopped on it both ways ("A way is confirmed by a body"). What that leaves:
  - the 90 ways stopped one way only and the 101 where the sweep passes are not settled. A body run at each, as the Foundry's doorway was first proved (docs/session.md section 217.7), would settle them;
  - the 2,563 ways no body could be placed before are not walked;
  - the split into dungeons still reaches over a closed way, so the rooms past it stay in the map as rooms no walk reaches;
  - a generated ground's walk proof still closes what it finds (docs/session.md section 217.4).
- **`TODO(maps-portal-walls)`:** no walk the map measures keeps clear of the dungeon's portals. The runner keeps 3.14 m off every portal (`PortalKeepOff`: a portal takes a body on touch), except the one it walks to, and a body beside a portal may walk away from it. That depends on the walk's goal, which a way or a leg shared by every walk cannot carry. Tried and set aside: the portals as walls of the ways and the legs cut walks to the exits and out of the arrival rooms (the route check: 7 dungeons). The walks that pass a portal's room checked so far (the Abode's and the Holding's best spots by their exit) pass 7.5 m from it.
- **Plate doors (closes `TODO(maps-plate-links)`):** the maps keep every plate a wall, a door's plate too: a plate's own row holds no link (all 862 have none in the map's objects); a door's levers and plates are its children (landblock_instance_link). The route check reads that side of the link: a plate door opens when her walk reaches its plate's room before the door, and a room whose only plates open doors is walked over them ([dungeon-fit.md](dungeon-fit.md), "Routes"). The spot ranking's walk still takes a plate door's plate for a wall.
- **Levers on a floor of another cell (closes `TODO(maps-lever-cells)`):** see "Levers" under the rules. The Foundry's two levers stand in 0x01160244, so the route check walks to them.
- **Standing jumps over plates at her flight:** the maps search the jumps over plates with the plate body (Jump 178). At her flight (Run 322, Jump 352: 21.31 m on level ground at 10.79 m/s) the rule still finds none over Aerfalle Keep's mana-blight and dispel plates 0x701F50CB and 0x701F50CC: the hallway 0x01F50225 they lie in has 3.0 m of headroom over its floor (its neighbours 6 m) against her 1.835 m, so the highest arc under its ceiling rises 1.07 m and flies 10.06 m against the 9.97 m the walls need, and a late frame's bar (0.08 lower) leaves 8.05 m (`PlateJumps.ApexAt`, `FlightAt`). Her own body lands short too: standing long jumps from 1 m back of the walls, northward and southward, at every bar the pilot tries (1.0 to 0.3), planned on the ghost and played on the body (`KeepPlateJumpDatTests`); bars 0.27 to 0.2 also land short (a probe, cache/m6/lady-aerfalle/notes.md). The route steps on them.
- **`TODO(maps-hotspot-ways)`:** a hot spot (2,272 in the maps: acid, fumes, hot and chilly air, magma) is no wall of the walk. It hurts while she stands in it, so its cost is the damage she takes crossing it, which no rule prices yet.
- **Drops on a walk:** her walk in takes a one-way drop whose falling damage does not kill her (the Redoubt's walkway, 6 m), which the bot's planner today never does. The M7 runner must walk the drop or be given the walk without it.
- **Leaps.** From each drop's start, toward its landing, the pilot's hop off the brink by the plate body (Run 103, Jump 178; `PilotLegs.Prove`'s quick search: a walking hop on the lowest bar, then a running jump on a full one, `DatSpotWorld.LeapsOf`) that comes to rest in another room within the step-up of the brink is a `leap` way, one way, its need the flight that landed. Tenkarrdun Foundry's trap corridor at z -66 (x 20) is one: a body stands at y -70.5 in 0x0116018E and again from y -79.5 in 0x0116018F (the stand scan of 2026-11-28), with no ground between, and the running jump lands in 0x0116018F (11.28 m of flight); the Forge Golem Gen 7366's rooms (0x01160158) are reached past it (`ArrivalAndStepDatTests`).
- **Jumps up and across** (`DatSpotWorld.JumpsFrom`, `DatSpotWorld.Jumps.cs`): from each room's floor, toward each room across a gap it does not walk to (through a portal into a cell with no floor, or a doorway the room graph does not walk; that cell when it has a floor, and the rooms past its portals), a body jumps: a running jump from 8 and 5 m back from the take-off, then a standing long jump from 10, 7, 4 and 1 m back (she runs while the bar fills). The take-off is the opening's sill at its centre and a quarter of its width either side, 0.5 m inside, or for a flat opening (a shaft's ceiling) the floor's edge nearest the aim; the aim is the far room's floor nearest a point 0.75 m past the opening into it. A target above twice the body's full-bar jump height (9.6 m), below the floor by more than a step, or past its full-bar flight and 1 m is not tried. Each jump is `PilotLegs.Prove` (planned on the ghost, played on the body, the bars its own), by the reach body: Run 322 and Jump 352, Qwinnie at level 80 with her buffs, the ladder's top (cache/dungeon-fit/runs/Qwinnie/afd34c43070b). The plate body (Run 103, Jump 178) makes the Lower Reservoir's jump up and across but not the one through the window (`PilotLegs.Prove` on the three, 2026-11-28), and the route proves every way again with her own body. The first jump that comes to rest in a room the first does not walk to is a `running-jump` or `standing-jump` way, one way, one a pair of rooms, when it also walks as the route plays it and from 0.2 m ahead, behind and to either side of its start (the live walk walks her that near first: [wayfinding.md](wayfinding.md), "The live walk's legs"). Its climb holds the take-off (a running jump's) and the aim, which sets its heading; it may come to rest off that line, past the opening. A landing on a ledge above the far room's floor is a way only when the hop off it lands on that floor (`MapWay.Ledge`: the jump and the hop are one leg). The search's walk-to set is the room graph's walks into rooms with a floor: a drop, a leap or a step does not count (the Lower Reservoir's step 0x02ED011B to 0x02ED0118 is one no body walks). The spot ranking takes none of these ways (they are the reach body's), the route check each one her body walks.
  - **Every proof on a body of its own** (`MapWayLegs.ProveFresh`, the leaps and the route's proofs too): a body reused from proof to proof does not jump the same. The window jump walked after 229 other proofs on one body and was refused on a fresh one, and one fresh body after another gives the same answer each time. A body and its world take about 1 ms to make.
  - **The Lower Reservoir** (`DungeonLegsDatTests`, Exhaustive): 182 cells, 56 targets, 261 jumps proved in 2.5 s of the landblock's 4.0 s; 4 ways: a running jump up out of the shaft's floor 0x02ED0114 onto 0x02ED011F, standing long jumps across the shaft both ways (0x02ED011F and 0x02ED0118), and a standing long jump from 0x02ED0118 through the window 0x02ED011E onto its sill and the hop off it into 0x02ED011C, whose doorways walk to the exit portal's room 0x02ED0112. Without them the walks and the drops from the shaft's floor do not reach it.
  - **The cost, world-wide** (the maps run e40a5d11607d, beside a live run and other agents' tests): 83,558 targets, 735,771 jumps proved, 7,412 landed; 7,409 `running-jump` and `standing-jump` ways in the maps; 898.8 s of the threads' time. The run took 13.7 min where the runs before it took 3.0 to 4.7 min, and built 859 dungeons where they built 860 (which two the jumps joined is not known yet: compare the two runs' `index.json`).
  - **The route check** (Qwinnie's level-80 sheet, cache/dungeon-fit/runs/Qwinnie/afd34c43070b, Lockpick 360, on those maps): the Lower Reservoir's Repair Golem and its way out pass; the way out is walked from the arrival with the standing long jump from 0x02ED0118 through the window and the hop off its sill (bar 1.00, a flight of 16.2 m, no falling damage), after the 18 m drop from 0x02ED0153 to 0x02ED0115 (32 falling damage of her 264 health).
- **Ways in from the land** (`DatSpotWorld.WaysInFromTheLand`, `DatSpotWorld.Land.cs`): a building's legs ([wayfinding.md](wayfinding.md), "Jump and drop legs"), not the maps' own search. Through each portal of the
  building's rooms that opens onto the land: a drop from 0.7 m outside its sill when the floor just inside lies lower than the land by more than a step; and along each of five headings (straight in, 20 and 40 degrees to
  either side), from 1.5 and 3 m back from the opening, a running jump from 5 m behind its take-off, then standing long jumps from 1 and 4 m behind it, aimed at the floor 0.75 m, then 2 m, inside (the opening's own cell's
  floor, else the floors of the rooms past it). Each is proved by the caller's body, with whatever stands in its world; the first that comes to rest on a floor of the building, within the step-up, and walks from 0.2 m
  ahead of its start, behind it and to either side too (the jumps up and across' own rule, `DatSpotWorld.Robust`), is a way: one a kind, heading and opening. The distances and headings are Lifestone's own.
- **From sill to sill** (`DatSpotWorld.SillJumps`, off for the maps' files): the jump search aims a landing at the first floor past the gap, and starts its run-up on the room's own floor. Between two doorways
  too thin for either, over a cell with no floor that holds something to stand on, it finds nothing. With the switch on, a pair of rooms whose ordinary jumps all came to rest in such a cell is tried again (a `sill-jump`): a run-up
  that starts 3, 2 or 1.5 m back, in the room or one it walks to, and a landing in the far room or one it walks to. The jump key goes down late ([wayfinding.md](wayfinding.md), "Jump and drop legs"). The legs of a live walk are
  searched with it for a role that jumps so (`CharacterRole.JumpsSills`, the swordsman; `DungeonLegs`), and each is proved by the walker's own body. The mage's walks are made without it: in 0x0153, the dungeon of the Four
  Stones of Jojii, it would add four jumps to her ways. The Carved Cave's shaft 0x018F0234, with four planks at the height of its two sills, is crossed so between 0x018F0227 and 0x018F0235, both ways, at every Run tried
  from 60 to 322, from the start and from 0.3 m to any side of it (`LostLightDoorsDatTests`, `LostLightWalkDatTests`). A map's file does not have the way: the map of the Carved Cave stops at the shaft.
- **`TODO(maps-floorless-pit)`:** a pit whose brinks lie inside cells with no floor polygons is not found by `PitFinder` (a floorless cell between two rooms, brinks at the doorways' sills); a leap finds one whose near side has a drop. One still cuts the Lady Aerfalle quest's walks, measured by where a body stands (`RoomStanding.StandsAt`):
  - The Aerlinthe Lower Reservoir's ledge cell 0x02ED011B stands a body only at its corner by 0x02ED011E (49.5, -15, -120); its doorway from 0x02ED0118 (45, -10, -120) opens over a 6 m drop into 0x02ED0114. The exit portal's rooms (0x02ED0112, 0x02ED011C) lie past it, and their only way to the rest is the 6 m drop from 0x02ED011C, one way.
  - **The way out, found on the dats** (`LowerReservoirExitDatTests`, her Run 322 and Jump 352): 0x02ED011B is the air of a shaft over 0x02ED0114's floor (z -126), between 0x02ED0118 (west) and 0x02ED011F (east), both at z -120; the window 0x02ED011E in its south wall (sill z -120) opens 6 m above 0x02ED011C. Of 14,976 jumps from where a body stands in the golem's rooms (0x02ED0105, its stair 0x02ED0113, 0x02ED0114, 0x02ED0111; 24 headings, a standing long jump and a running jump at bars 0.35, 0.7 and 1), none rests in the window or the exit rooms. From the shaft's floor four legs reach them, each walked on her body with no falling damage: a running jump up the east wall onto 0x02ED011F (bar 1.00); a standing long jump west across the shaft to 0x02ED0118 (bar 1.00, 15.73 m); a standing long jump south-east from 0x02ED0118 (36.6, -6.8) through the window onto its sill (bar 1.00, 16.24 m); a hop off the sill 6 m down into 0x02ED011C, whose doorways walk to the portal room 0x02ED0112.
  - The jumps up and across (above) find that way out from the search; the four legs above are the hand chain it was first found by.
- **The Empyrean Facility's shaft** (`TODO(maps-empty-dungeon)` in its two maps; `EmpyreanFacilityDatTests`). The three levels' arrivals stack in one shaft at (50, 0) of 0x8904. The Lower Level's (0x8904014D, z 0.005) has floors and four doorways. The Middle's (0x890401D0, z 11.5124) and the Upper's (0x890402C4, z 23.5124) lie in 10 m boxes with no floor polygons, four solid walls and only flat portals, 0.49 m under the floor height of the bridge cells above (0x89040241 at z 12, 0x89040335 at z 24).
  - The maps' placement (`OfflineWalker.Place`) drops a body 5.5 m onto the box's floor, which it cannot walk out of: the maps hold no rooms for either level.
  - The client teleports a player with a sliding `SetPositionSimple` (`SmartBox::TeleportPlayer`, 11.6096 0x004539B0). A body first set down on the Lower Level's floor and teleported to the Upper's point stands there, and steps east into 0x8904034F and west into 0x89040315 at z 24.005. One set down on the box's own floor and teleported the same way falls again. So where she lands hangs on the ground the body stood on before, as our port carries it, and in play that is where she used the portal (0x2545002E).
  - Not known yet: which retail does. The maps keep the placement's answer until a live arrival or a retail capture settles it.
- **`TODO(maps-missing-arrival)`:** three Outer Courtyard portals name cell 0x...02EF of landblocks 0x0364, 0x0366 and 0x0368, which the dats do not hold.
- **The mixed-pack model** is the simulator's: each creature in turn, the costliest a second of killing first, no healing during the fight (`Commands.MixedDeathChance`); the unmerged `InFight` (the client's kill order and heals) would replace it.
- **Closed:** `TODO(ground-draft-nested)` (a made generator that regenerates is drafted with its creatures; one that does not, or that its maker picks at random, is `TODO(ground-draft-nested-idle)` or `TODO(ground-draft-nested-pick)`).
- **Closed this round:** `TODO(maps-plate-ways)` (plates are walls of the ways and of the legs in rooms, their standing jumps ways); the walk in routed by the spawns, not by the hand lists' no-go cells; pits and drops found; `TODO(maps-pit-need)` (each pit measured by the runner's own jump); `TODO(maps-pit-jumps)` (the last two slots reached by where their bodies stand); the draft's linked generator (a linked creature that is also a generator is a slot: the Cave of Alabree's 18 Shreths; DenRoomGraphTests and GroundDraftTownTests no longer special-case it); `TODO(maps-mana)`, `TODO(maps-death-anim)`, `TODO(maps-rng-weights)`, `TODO(maps-alert-sight)`, `TODO(maps-approach-wakes)`, `TODO(maps-hazards)`, `TODO(maps-mixed-pack)`, `TODO(maps-portal-max-level)`, `TODO(maps-drop-damage)` (a drop's falling damage against her maximum health), `TODO(maps-attackable)` (a kind she cannot attack fights only with a TargetingTactic, and then no pack with it is safe).

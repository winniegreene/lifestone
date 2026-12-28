# The fight simulator

`tools\fight-sim.ps1` runs ACE's own combat code offline and prints what the server would do. It exists so that
nobody guesses a game number: whether a spell lands, what a hit is worth, how long a kill takes, what a creature does
to the character, where the experience is. The rule that sends agents to it is in `CLAUDE.md`, "Numbers come from the
corpus".

## What it is

- **The server's code, not a model of it.** The tool loads the pinned ACE build (`server\runtime\ace` of the main
  checkout, ACE 95ef426d) and builds real server objects in memory:
  - a creature from its world-database weenie, as a generator builds it (`WorldObjectFactory.CreateNewWorldObject`);
  - the character from her saved shard rows, with the constructor a login uses: her skills, enchantments, armour and
    caster are what the server last saved (it saves a player every 300 s and at logout). A save taken mid-fight holds
    the creatures' debuffs on her that second (Qwinnie's of 2026-11-22: 8, a Lightning Vulnerability IV among them,
    some with 0 s left). They wear off before her next fight, so the restore takes every harmful enchantment off and
    names them (`her save: ...`, `World.TakeOffDebuffs`). Before that, every figure on a sheet saved mid-fight was
    worked out with them on her.
- **Each number is a call into ACE:**
  - a spell's strike: `SpellProjectile.CalculateDamage` (the resist roll, the critical roll, the skill bonus, the
    wand's modifiers, the target's resistance), then the ratings step of `SpellProjectile.DamageTarget`;
  - a physical attack, a creature's or the character's own swing: `DamageEvent.CalculateDamage` (the evade roll, the
    body part, the armour on it, the resistances);
  - a monster's choice of attack: `GetNextAttackType`, `GetCombatManeuver`;
  - timing: the dats' animation lengths through ACE's `MotionTable`;
  - spawns: the world database's placements, the generators rolled by ACE's own `SelectAProfile`.
- **Where it re-expresses a sequence** (the order of a monster's attacks, the casts of a kill), the code cites the
  ACE file it follows.
- **What it never does:** write to a database, open a socket, enter an object into a world, or save anything. It
  writes only under `cache\fight-sim\`. It runs beside the live server, and any agent may run it from any worktree.
- **It also writes the client's creature tables again** from the world database: the `bestiary` command, below.

## Commands

```powershell
pwsh -File tools\fight-sim.ps1 her                        # her sheet as last saved
pwsh -File tools\fight-sim.ps1 creature "Shadow Wraith"   # a creature as the server builds it
pwsh -File tools\fight-sim.ps1 cast "Flame Bolt VI"       # one cast, timed piece by piece
pwsh -File tools\fight-sim.ps1 matchup 22593              # her against one creature
pwsh -File tools\fight-sim.ps1 matchup 22593 --explain    # with ACE's working for its attacks
pwsh -File tools\fight-sim.ps1 matchup 1628 --wield "Minor Smoldering Atlan Wand"   # as if she held that caster of her packs
pwsh -File tools\fight-sim.ps1 matchup 1629 --her "Holtburg Brawler" --wield "wcid:12750;wcid:93"   # his swings with a fresh sword and shield
pwsh -File tools\fight-sim.ps1 matchup 11540 --wear "wcid:48"   # as if she wore a fresh Studded Leather Coat
pwsh -File tools\fight-sim.ps1 matchup 22520 --her "Holtburg Brawler" --peace   # what it does to him while /lifestone holds him
pwsh -File tools\fight-sim.ps1 matchup 11 --at-once 9     # the fight with her heals for nine on her too
pwsh -File tools\fight-sim.ps1 matchup --pack "11x3,22510x2,236x1"   # a mixed pack on her at once, with her heals
pwsh -File tools\fight-sim.ps1 matchup 11 --trace         # every cast and vital of the first fight with her heals
pwsh -File tools\fight-sim.ps1 matchup 11540 --element pierce   # her bolt the pierce line's, as on a ground she casts pierce
pwsh -File tools\fight-sim.ps1 matchup 11540 --in-hand pierce   # a tie between lines goes to pierce, the line in hand
pwsh -File tools\fight-sim.ps1 rank --min-level 60        # every placed creature and ground, for her
pwsh -File tools\fight-sim.ps1 bestiary --check           # the tracked creature tables, written again and compared
dotnet <bin>\Lifestone.FightSim.dll kills --her <name> --wcid-list <maps run>\wcids.txt --kills-file <file>   # her numbers for the dungeon maps' spot ranking
pwsh -File tools\fight-sim.ps1 her --set "War Magic=420,health=300,level=80"   # her sheet as a what-if, in memory only
pwsh -File tools\fight-sim.ps1 sheet --sheet-file <file>   # her sheet as JSON (dungeon-fit's cache key)
pwsh -File tools\dungeon-fit.ps1 -Her <name>              # which dungeons she can run (docs/dungeon-fit.md)
pwsh -File tools\fight-sim.ps1 help                       # every option
```

- **`her`** answers "what does she have": base and buffed skills, vitals, every enchantment on her and its time left,
  what she wields, the attack spells in her book. For one who swings, also his melee skills, his weapon and shield as
  ACE reads them in a fight, and the time and stamina of every swing. Read it before stating anything about her.
- **`creature`** answers "what is it": health, stamina and mana, what a heartbeat gives its health and how far apart
  its heartbeats are, its Run skill, its scale, how near it sees a player
  and hears its kind call, its tolerance, its defences, the damage it takes by type, its attacks, its spell book and
  how often it casts. A name that fits several weenies is refused with the list; pick one by its id.
- **`cast`** answers "how long does a cast take and can she cast it": the windup and the cast gesture (the spell
  takes effect at its end), then the server's wait before she is free again, and her chance the cast does not fizzle.
  That wait is ACE's `FinishCast` (Player_Magic.cs:982): a fixed 1.0 s for a player who is not `FastTick` (not a
  player killer), whatever the gesture; the motion table's return to Ready only for one who is. The live log shows it:
  an opener's "You cast ..." line comes 1.0 s before the server ends the cast (Dora, 2026-12-03 11:28:52.243 and
  53.242, `cache/dora/b2612030744-10-auto-crater-caves-dungeon-019a-1`).
- **`matchup`** answers "can she fight it":
  - her spells on it: the chance each lands, the hit sizes, casts, seconds and mana a kill;
  - its attacks on her: each attack's rate, land chance and hit size, sampled over separate fights that each start
    with the creature fresh (a caster spends its mana in its opening);
  - the race: her health lost a kill, and her chance of dying with one to six on her at once if she never heals;
  - with her heals: the same one to six on her (and `--at-once N`) with every cast of hers chosen by the client's own
    rules and played through ACE: her chance of dying, of running out of mana with creatures alive, her lowest health,
    the heals she casts, the mana she spends and the seconds to clear (below, "With her heals");
  - the experience a kill pays and the ceiling an hour of nothing but casting would reach;
  - her recovery: what each of her drains, heals and stamina spells gives a cast (ACE's own cast on the real objects),
    her own regeneration, and the stamina-to-mana dance at its best threshold;
  - all in: the rate with the health lost and the mana spent paid back between pulls, for one to six at once; then
    the same with the fight played with her heals ("ALL IN WITH HER HEALS"), whose rate is the one to read: a pull
    earns only while no more than one fight in ten ends with her dead or out of mana.
  - For one who swings: every height and power in place of her spells, its attacks with his shield counted, and the race
    with his stamina and his own regeneration counted. There are no heals in it, and no recovery between pulls ("The
    swing", below).
- **`matchup --pack "11x3,22510x2,236x1"`** answers "what does this mix do to her": the creatures named (a weenie class
  id or an exact name, then `x` and how many) on her at once, each with her bolt on it and its damage a second, the
  kill order, and the fight with her heals beside the same fight with bolts only and with the vitals policy's fills
  left out ("no fills": not a client rule, a measure of what the fills add or cost). For one who swings it plays the race
  alone.
- **`--trace`** (on `matchup`) prints every cast, its reason, its outcome and her bars of the first fight with her
  heals of each pack: the way to check a verdict by eye.
- **`matchup --with "Frost Bolt VI;Force Bolt VI"`** answers "what would a scroll buy": the named spells are tried
  as if she knew them and marked in the table.
  - The same option gives the fight with her heals the life spells she lacks (on `matchup`, `matchup --pack` and
    `rank`): a Stamina to Mana Self, Drain Health Other, Heal Self or Drain Stamina Other level named there joins the
    levels her rules may choose, cast through ACE with her own skill as a learned one, and is marked `*` in her spell
    line. Use it to stand a saved character in for a climber's kit (for example
    `matchup --pack "11x3,22510x2,236x1" --her Winnie --with "Stamina to Mana Self II"`): her vitals and skills stay
    the saved character's unless `--bars` sets the vitals.
- **`--bars "health=84,stamina=154,mana=161"`** (on every command) answers "what if her bars
  were a climber's": each named maximum is set by raising or lowering her vital ranks in memory until ACE's own
  maximum reaches it, and the bar is filled, so every cast, drain and heartbeat reads it through ACE. The line printed
  first says what changed. Her attributes and skills stay the saved character's. Take the figures from a live log
  (the `[fight] vitals policy` lines give `health a/b stamina c/d mana e/f`), and name the log in the note.
- **`--set "Focus=250,War Magic=420,Life Magic.base=350,health=320,level=80"`** (on every command) answers "what if
  her sheet were this". It works like `--bars`, for attributes, skills (ACE's names, spaces allowed), vitals and
  level:
  - each figure is reached by raising or lowering her ranks in memory until ACE's own figure reaches it, a skill's spent experience with them (ACE raises a used skill from its experience, so ranks set alone are undone by her first resisted spell);
  - a figure is the one ACE reads with her enchantments in, and `Name.base=N` the one before them;
  - attributes go first, because skills and vitals are worked out from them;
  - a skill she has not trained is trained in memory, and the printed line says so;
  - the level opens or shuts portals in the dungeon maps; ACE's rolls do not read it.

  `tools\dungeon-fit.ps1` passes it on ([dungeon-fit.md](dungeon-fit.md)).
- **`sheet [--sheet-file FILE]`** writes her sheet as JSON after the stand-ins: her level, attributes, vitals and
  trained skills, her spell book, what she wields, her enchantments without their time left, and the quests that let
  her through a portal. dungeon-fit keys its cache by the file's SHA-256.
- **`--healed`** (on `kills` and `packs`) makes the death figure the spot ranking reads the share of fights with her
  heals that are not won: she died, ran out of mana or stalled. These are 200 fights at each size by default
  (`--healed-fights`); `kills` plays one to six on her, and `packs` plays each mixed pack. The bolts-only figure stays
  beside it (`death_bolts_only`), and the file's `death_bar` becomes `rank`'s healed bar of 1 in 100. It changes nothing
  for one who swings, and the file says so.
- **`--distance M`, `--hands-wait S`, `--send-wait S`, `--turn-degrees D`** (on `matchup`, `matchup --pack`, `rank`
  and `kills`) are the inputs of a kill's two ends that only play knows ("The kill", below). Each defaults to 0: the
  target at contact, no wait and no turn, and `matchup` says which were given.
- **`--switch-degrees D`** (the same commands, and `packs`): the angle she turns through when a fight's cast goes at
  another creature than the one she faces ("The clock", below). Default 0.
- **`--contact-spans "S,S,..."`** (on `matchup`): the seconds from a creature's first damage line on her to its death
  in each of her kills in contact, alone and in packs, as Dora's measure takes them for `live_dmg_s`. `matchup` then
  prints its damage on her read over these spans the way the measure reads the log ("Damage on her as the measure
  reads it", below).
- **`--start-health N`, `--start-stamina N`, `--start-mana N`** (every command that plays the fights with her heals):
  her vitals at a fight's first try, each at most her maximum. Default: her maxima ("The clock", below).
- **`--starts "H/S/M,..."`** (the same commands, in place of the three above): her health, stamina and mana at the first
  try of each fight in turn, one entry a pull as a live log gives it ("The clock", below). Giving both is refused.
- **`--quests "A;B"`** (on `kills` and `sheet`) treats these quests as held. `kills` writes `quests` (and `sheet` writes `portal_quests`): the ones she
  holds and cannot solve again, which is ACE's portal check (Portal.cs:246-255), plus these. The spot ranking then
  opens the portals they gate.
- **`--packs-reuse`** (on `packs`) keeps the rows an existing packs file holds and fights only the packs it lacks.
- **`--build FILE`** (every command) fights as a build grown on the base character: the build file's six starting
  attributes, grown to `--build-level` (default the base's level) by the climber's own spending rules, with her buffs
  re-cast at the grown skills (`--build-buffs self`, the default), kept as saved (`--build-buffs base`), or the buff
  bot's round and what it does not hold (`--build-buffs bot`). **`grow --build FILE`** prints the grown build stat by stat beside the base as saved. See
  [dungeon-fit.md](dungeon-fit.md), "A build at any level".
- **`kills` rows** also hold `magic_defense`, the creature's Magic Defense as ACE reads it with its buffs in
  (`GetEffectiveMagicDefense`), and `land`, the chance her chosen bolt is not resisted. That chance is ACE's resist
  roll on her War Magic (WorldObject_Magic.cs `MagicDefenseCheck`). Resisted bolts are already counted in
  `seconds_per_kill` and `mana_per_kill`; fizzles are a separate roll. dungeon-fit's report shows both fields. For one
  who swings, `land` is null and `swing_lands` and `melee_defense` stand in their place ("The swing", below).
- `kills` and `packs` take `--set`, `--enchant`, `--bars`, `--wield`, `--wear` and `--with` (bolts as if known). Both restore her afresh from
  the shard when a creature leaves her changed, and the file lists each restore under `her_restored`. `rank`'s own
  drift only reports (`TODO(fight-sim-rank-her-drift)`).
- **`--enchant "Lightning Protection Self VI;Armor Self VI"`** (on every command; on a build, after its own buffs) answers "what if this level of
  a line were on her": each named spell (named exactly, separated by semicolons) is stood on her as her own cast, in memory only. Every
  enchantment of its category on her is taken off first, by ACE's own `EnchantmentManager` calls, so a lower level stands in for a higher
  one. The line printed first names what was taken off. Each sampled fight puts her registry back to this one.
  - First use (2026-11-22, level 73, the Nubilous Golem of the Atlan wand's hunt): its Lightning Bolt IV hits her for a mean of 25.2
    (most 46) under the buff bot's Lightning Protection VII, 25.5 (most 46) under her own VI, and 59.6 (most 96) under level I, the weakest
    line standing for none. The live log's hits after the bot's line lapsed were 94 and 136.
- **`--wield "<item>;<item>"`** (on every command) answers "what if she held that": each caster, melee weapon or shield
  named goes into her hands in order, in memory only, by ACE's own calls (`tools/fight-sim/Wield.cs`). An item is one of
  hers by its name, or by its object id as `0x...` when two share a name. It can also be `wcid:N`, made fresh from the
  world weenie. The option may be given more than once.
  - What ACE refuses it beside comes off first: the item in the same slot, and one in the other hand it cannot stand
    beside (`Player.CheckWeaponCollision`: no shield beside a caster or a two-handed weapon).
  - The unwield takes the old item's spells off her. The wield casts the new one's when it has mana and she meets its
    activation requirement. Its wield requirement is printed and not checked. Run the command with and without it and
    compare.
  - `her` lists what ACE reads of the caster in her hands: its own elemental bonus, Mana Conversion bonus and melee
    defence; a quest weapon's resistance cleaving (an Atlan weapon strikes as if its target had a vulnerability of
    1 + its ResistanceModifier to its element); whether she has mastered it (the x1.05 on every spell, which a
    weapon that "seems tough to master" does not give); and the three modifiers with her auras in, as a fight reads
    them.
  - First use (2026-11-18, level 82, a Tusker Slave): her fire line's level VII hits for a mean of 169.2 holding the
    Piercing Sceptre and 381.5 holding the Minor Smoldering Atlan Wand; a kill takes 2.93 casts and 9.9 s against
    1.58 casts and 5.3 s.
- **`--peace`** (on every command) stands the character in peace mode, as `/lifestone` does for the whole of its motion
  (`Player_Location.cs` `HandleActionTeleToLifestone`). ACE then counts no shield (`Creature_Combat.cs` `GetShieldMod`)
  and none of what a weapon adds to the Melee Defense (`WorldObject_Weapon.cs` `GetWeaponMeleeDefenseModifier`). Read
  "its attacks on him"; the swings and casts of such a run answer nothing.
  - First use: a swordsman of level 30 on his own buffs, with the Sword of Lost Light and the Superior Shield, against
    a Tusker Redeemer (22520). One of them takes 3.69 health a second from him in peace and 0.59 in his stance; its
    largest hit is 64 and not 23. Live a swordsman of that level lost 107 and 113 health to six of them over two such
    ways home (Dora's runs `t30-b`, 2026-12-24 17:30:32Z, and `t30-c`, 17:46:59Z), and 107 with a hit of 64 among them
    over a third (`t30-b`, 17:23:42Z).
- **`--behind`** (on every command) puts what attacks him behind him, where ACE counts no shield
  (`Creature_Combat.cs` `GetShieldMod`: more than 90 degrees off his front). Every other report has it in front. With
  several round him some of the hits are of this kind, so the largest one in a live log can be over the plain report's.
  - First use: a swordsman of level 30 on his own buffs, with the Superior Shield, against a Tusker Redeemer (22600).
    Its hits take 7.1 health on average from in front and 19.9 from behind, a critical 19 and 52. The largest hit on a
    copy of him with several of them round him was 41 (Dora's run `t30-d`, 2026-12-24 21:43:54Z).
- **`--power P`** (for one who swings) tries his swings at the power `P` too, 0 to 1, beside the three always tried ("The
  swing", below).
- **`--wear "<piece>;<piece>"`** (on every command, after `--wield`) answers "what if she wore that outfit": each piece
  goes on her in order, in memory only, by ACE's own calls (`tools/fight-sim/Wear.cs`). A piece is one of her items
  (armour, clothing or jewellery) by its name, or by its object id as `0x...` when two share a name. It can also be
  `wcid:N`, made fresh from the world weenie, for a piece that is banked, in the villa or not owned.
  - Every worn piece ACE would refuse it over comes off first, with its spells and its set's. For clothing and armour
    that is each piece whose ClothingPriority overlaps (`Creature.GetEquippedClothingArmor`): a coat takes off the
    robe, not the shirt under it. For jewellery it is the piece at the slot; a ring or a bracelet goes on the free
    hand first.
  - The piece's spells are cast when it has mana and she meets its activation requirement, her Arcane Lore against
    its ItemDifficulty (`WorldObject.CheckUseRequirements`). Its set's spells are cast by `Player.EquipItemFromSet`.
    Its wield requirement is printed and not checked.
  - One line a piece names what went on (its ArmorLevel and the parts it covers), what came off, and which spells
    are lit or off and why.
  - `her` lists the clothing she wears after the change, each with its ArmorLevel and its own armour enchantments.
    It then gives each body part's armour level as a blow reads it (`Monster_Melee.cs` `GetArmorLayers` and
    `GetArmorMod`): the pieces covering the part, then her Armor Self. Resistances by damage type are not in it.
  - First use (2026-12-06, Qwinnie at level 60, the Armored Tusker, weenie 11540):
    `pwsh -File tools\fight-sim.ps1 matchup 11540 --her Qwinnie --wear "wcid:48"`. The fresh coat (ArmorLevel 90)
    takes off her Pathwarden Robe (ArmorLevel 50, +200 from her own Impenetrability). Her armour level falls from
    725 to 565 on the chest and abdomen and from 525 to 365 on the arms, and her head, legs and feet lose the robe (head and feet 525 to 275, legs 725 to 475). The
    Tusker's bludgeon hit goes from a mean of 4.7 (most 15) to 9.1 (most 36): 1.93 to 3.74 health a second. Without
    heals, three on her kill her in 0.1 % of fights before and 46.2 % after. With her heals, six on her kill her in
    0.0 % before and 6.6 % after.
- **`kills`** answers "what is each placed creature to her", for the dungeon maps' spot ranking (docs/dungeon-maps.md):
  for every weenie class of the list, the rank's own evaluation (her fastest bolt, seconds a kill, her chance of
  dying with one to six on her at once), the experience a kill gives her, her cast range with that bolt (ACE's
  `Player.VerifySpellRange`) and the bolt's speed (its projectile's MaximumVelocity), with the rank's open-ground bar.
  It writes one JSON file. Its options are named apart from `--out`, which the PowerShell wrapper cannot pass: run
  the built tool directly.
- **`rank`** answers "where is the experience": every creature the world database places, fought once each, by
  experience for her casting time, and every landblock by what clearing it over and over would pay.
  - **How many come at once** is computed, not assumed. The server's rule (Monster_Awareness.cs `AlertFriendly`): a
    creature that wakes alerts every sleeping creature of its own kind standing within that creature's hearing range.
    `rank` applies it to the placements' own coordinates, and takes a generator's camp as one pack. For the Tusker
    Quarters it gives 5.4 at once; the live log of 2026-11-15 shows five on her.
  - **Her chance of dying** is given against one, and against that pack, from full health with no healing.
  - **With her heals** (`dies pack healed`, `oom pack`): the same pack with the fight played by her own rules, 300
    fights (`--healed-fights`) at each of the two whole sizes around the census's mean pack, taken in proportion, at
    most 12 at once and not capped at six. The fights bolt with the client's war pick (below), screened from her
    spells by damage rate, estimated time to finish and recovery cost. They cost little: `rank --her Winnie --min-level 5 --max-level 40` took 96.6 s before
    them and 102.6 s with them (2026-11-19, the same machine beside the live run).
  - **The way in** is the portal the world database places that leads to the landblock, with its level limits.
  - The last two tables list the grounds she may enter now whose packs do not kill her: with no healing (no creature
    that makes up a twentieth of the ground killed her in more than 1 of 200 fights against its own pack), and with
    her heals (no such creature ended more than 1 fight in 100 against its own pack with her dead or out of mana).
  - Every existing column keeps its place; the healed ones come last on each row and in each `.tsv`
    (`dies_pack_healed`, `out_of_mana_pack`; the grounds' `.tsv` adds `worst_not_won_healed`).
  - For one who swings, the time ranked is his swinging time with the wait after each kill in it. The healed columns are
    empty, and the creatures' `.tsv` ends with his swing's own columns.
  - The full tables go to `cache\fight-sim\rank-<name>-<levels>.tsv` (every creature class) and `.grounds.tsv` (every
    landblock).

- **`trivial-history`** and **`climb-check`** read the climbs' game logs on the sheet nearest her level then
  ([rating.md](rating.md), sections 9 and 8): the walks' fights with the owner's table of cutoffs, and L4. They ask ACE
  nothing and write `<repo>\cache\rating\trivial-history-<utc>.md` and `climb-check-<utc>.md`.
  - `--climb-logs A,B`: the logs, a `*` allowed in a folder or file name (default: the sprint runs' and Dora's under
    the main checkout's `cache`). `--sheets DIR,FILE`: where the sheets are (default: the dungeon-fit runs and
    `cache\rating`). A build's sheet (`build-*`) and a sheet that records no save are left out.
  - Their files are named `RateCheck*.cs`, so dungeon-fit's fight code leaves them out as it does `rate-check`'s.
- **`rate-check`** sets the client's closed-form rating ([rating.md](rating.md)) beside ACE's own functions and a
  dungeon-fit run's files, in one process, and writes one report to `<repo>\cache\rating\check-<utc>.md` of the main
  checkout. It changes no number of the simulator's: dungeon-fit's fight code leaves its files (`RateCheck*.cs`) out.
  - `--run-dir <a run's folder>`: its `sheet.json`, `kills.json`, `packs.json` and newest level's `fit.tsv`.
  - `--ace-kinds N` (default 40) and `--noise-kinds N` (default 12): the kinds sampled through ACE, and how many of
    them again from the next seed; `--kinds A,B` adds weenie classes by id.
  - `--live-run <a run's folder> --live-sheet <that character's sheet.json>`: a live log beside both models.
  - `--no-grounds`, `--rank-level N`, `--maps DIR`, `--threads N`, `--report FILE`.
  - `--grounds-parts`: the grounds ranked again with one of the simulator's numbers at a time in the rating's place
    (its death chances, its seconds, mana and health lost a kill, its heal, its reach and bolt speed), and the
    simulator's own numbers through the same ranking. Every dungeon's best spot and round as each feed ranks it goes
    to `<report>-grounds.tsv`, every kind's numbers on both sides to `<report>-kinds.tsv`.
  - What each level compares, and the numbers, are in [rating.md](rating.md), "Accuracy".

## Her sheet as a file

`--her-sheet` also reads [live character saves from a sprint](sprint-history.md).
These contain the server rows before FightSim applies its usual fight preparations.
Use a numbered login, level or build JSON file. The companion client JSON is for analysis.

`sheet --sheet-file FILE` writes her figures (what dungeon-fit keys its cache by) and then her save: the shard rows
ACE's login restore took, which are her character row and its rows, her biota and its rows, and every item she carries
or wields with its rows. It also records the order ACE read the items in and her account's name, which her casts'
gestures are hashed from (SpellFormula.GetPlayerFormula). The rows are written and read through ACE's own shard model
(ShardDbContext's tables, columns and keys: `tools/fight-sim/SaveRows.cs`), so a row comes back as the object ACE's
query builds.

`--her-sheet FILE` on any command builds her from that save instead of the shard. It uses the constructor a login
uses, then the same stand-ins and the same debuff removal as a save (`tools/fight-sim/SheetSave.cs`). Use it when her
save has moved on: a climber re-created, or a sheet kept from a level.
  `rate-check --run-dir <run> --weenie a,b` prints what the rating reads of each kind on that run's sheet and stops: the
  outcomes of its arms with their attacks and rates, its damage on her, and her verdict with one to six on her.
- **Refused by name:** a sheet that lacks what a fight needs (`SheetCheck.Lacks`). That means no save, another format,
  no account name, or a missing row for her character, her biota, her attributes, vitals or skills, or an item she
  holds. A sheet written before the save was recorded holds her gear's names only, so it is refused.
- **Checked against its figures:** the her the save builds, with the command's stand-ins, must give the figures the
  file records. A sheet written with `--set` and read without it is refused, naming each figure that differs.
- **A shard backup:** `--save-dump FILE --her NAME` reads her rows from a backup of the shard
  (`server\runtime\backups\*.sql`, mariadb-dump). It picks her rows as ACE's reads pick them: her Container and Wielder
  rows, and a container's own. The file is read, never run. `sheet --save-dump ... --sheet-file` turns a backup into a
  sheet.

**The proof:** `sheet --round-trip --sheet-file FILE --pack "A x N,..."` writes the sheet and builds her from it. It
writes it again, and the text must be the same. Then it fights the pack with both hers from one seed, and the two
reports must be the same to the byte (exit 0, or 1 with the first line that differs).
`SheetRoundTripRunTests` (Tier=Tool) runs it on BSD Mage. On 2026-11-28 both were identical for BSD Mage (`7179x1`),
for Qwinnie as saved at level 11, and for Qwinnie at level 80 read from the backup
`ace_shard-20261128T0210Z-before-fresh-m6.sql` (`7092x2,7178x3,7179x3`, 100 healed fights).
## With her heals

The race above asks "how hard does it hit against how fast she kills it, if she never heals". The fights with her heals
ask "what happens when she fights it as she does": one to N creatures on her at once, every cast of hers chosen by the
client's own rules, every cast played through ACE on the real objects. Outcomes per fight: won, died, or **out of mana**
(creatures alive and no bolt or press her mana lets her try: the moment she must flee or die, counted apart, never a
win), or stalled (900 s with neither side won: Lifestone's own bound).

**Who decides (one engine: the client's rules, called, not copied).** The tool references `Lifestone.Client` and
`tools/fight-sim/InFightRules.cs` calls its rules in the fight's own order (`FightScenario.Choose`):

| Step | The client's rule called | Source in the client | What the fight gives it |
|---|---|---|---|
| The heal line | `FightEmergency.Wanted` and its hysteresis | `Session/Vitals/FightEmergency.cs`; the lines are `FightOptions`' defaults: floor 60%, safe 85%, margin 10% (D91) | her health; the incoming rate of `RecentHits` (the fight's `Picker.Rates.Hits`), fed every hit |
| The heal | `HealPick.ChooseNow` over Heal Self and each Drain Health Other level | `FightScenario.Emergency.cs` `EmergencyStepOwn`, `FightHealPick` | the drain at the fullest creature a drain takes from (`FightEmergency.Fullest`: health share; a kind whose `ResistHealthDrain` is 0 left out), its heal by `BuffStatMods.Transfer` (ACE's transfer arithmetic) at its live health, chance = cast chance x its resist roll; a wound-up level only within `EmergencySecondsMargin`; Heal Self at the highest level cast at `BuffOptions.DefaultCastChance` (`VitalsMeans.Pick`), its heal `MeasuredHeals.SelfSeed` |
| The fills | `VitalsPolicy.Decide` on `LadderLoader.WarMage.VitalsPolicy` | `FightScenario.VitalsPolicy.cs` `TryPolicyFacts` | presses she may try at the mana order's try chance (`ManaConversionModel.LandingChance`, `ManaOrderOptions.DefaultTryChance`); the health drains whose base mana she holds; one Drain Stamina Other level at `BuffOptions.DefaultCastChance`; each level's cast chance and a drain's share past its source's resist; the creatures on her (M6 heal spend, [session.md](session.md) section 119); the fight's own tally (attacks and damage a second, the burst, the biggest hit) |
| The kill order | `TargetSwitch.Decide`, folded over the creatures on her | `Session/Vitals/TargetSwitch.cs` | each creature's damage a second on her (the race's sampled mean) and her bolt's damage a second on it |
| The bolt | `CombatAttack.PriceSpells`, `FightPicker.Decide` and `WarBoltPick.CheaperFinisher` | `FightScenario.PickGate.cs`, `FightPicker.cs` and `Journey/WarBoltPick.cs` | the line in hand, available spells, mana, target health, distance and confirmed vulnerability |

**The war pick.** The bolt the fights with her heals cast, `matchup --pack`'s bolts, and the bolts `rank`, `kills` and
`packs` choose from are the spells the client's ladder fight casts at that creature (`tools/fight-sim/WarCap.cs`
`LiveSpells`, the client's own functions called):

- **The cap.** The highest level of the war line she casts at her settings file's plan chance (`Ladder.PlanCastChance`) on
  her current War Magic, buffs in: `SpellPlan.LevelAt`, the live level `AutopilotScenario.BoltLevel` logs as
  `ladder: bolt: ... cap=`, at most the fight's last level (`FightScenario.Levels`). A spell is cast when its level (the
  client's `WarSpellData` row, else ACE's) is at most the cap and its own chance reaches the plan chance
  (`FightScenario.ChooseOnLine`'s test): at War Magic 287 the level V, not VI (93 %).
- **The line.** `BoltElement.Lines` ranks each element's highest usable bolt by damage against this creature
  with the equipped caster. `FightScenario.PlanElement` then compares the time to kill with and without each
  matching vulnerability, using remaining health, cast times, resistance and recovery costs. An opener needs
  the spell, skill, mana, components and range to cast it. A vulnerability already on the target also counts.
  Only the stronger of resistance cleaving and the matching vulnerability applies. The caster's elemental
  bonus still applies separately. If no vulnerability helps, the bare damage order stands.
  The line in hand wins ties. The simulator holds no
  line, so `--in-hand E` names it (`matchup`, `matchup --pack`, `rank`, `kills` and `packs`), and it goes to the
  client's own tie rule; matchup prints it beside the creature's line. Without it a tie goes to fire, the line a fight
  starts on when no ground plan names another. `matchup --element E` forces that line. `fight-sim elements` prints the
  vocabulary both take: each element, its line's name and its spell ids (the client's `SpellPlan.BoltLineNames` and
  `WarSpellData.BoltLineIds`).
- **The fire shapes.** While the line is fire, the fight also offers each war option line of the profile (the streak,
  the volley, the blast, the ring) at its highest level under the cap she casts at that chance
  (`FightScenario.WarBuildOptions`, `WarSpellData.HighestUnderCap`), and never an arc (`TODO(m5-war-pick-arc-line)`
  there). With any other line the bolt is the one option. The simulator checks the pack for shape components.
  `matchup` names omitted shapes that would require simulating multiple projectiles.
- **The table.** `matchup`'s spell table lists every spell she holds (the highest of each name family) and the
  client's own: a spell above the cap is marked `^`, one under it that the fight does not cast at this creature `~`,
  and the line under the table names the creature's line. `her` prints the cap and each line's level under it.
- **The pick.** `her bolt here` starts with the client's bolt line. The picker chooses an opener, a shape or a bolt
  at each decision. The table also compares individual spells over an entire kill.
- **Nothing under the cap.** When she holds no such spell the client's fight has nothing to cast and stops; `matchup`
  names it (`TODO(fight-sim-no-capped-bolt)`) and its fights with her heals bolt with the uncapped pick, and `rank`
  refuses to run.
**The kill.** A kill's seconds (`matchup`'s `s a kill` and `s w/ opener`, `her bolt here`, `kills`' `seconds_per_kill`,
`rank`) run from the client's first try at the creature to the strike that kills it (`Commands.Kills`, the pure parts in
`tools/fight-sim/KillEnds.cs`). The fights with her heals and the race keep the same ends ("The clock", below):

- **The casts between** are each ACE's whole cast: the windup and the cast gesture (`Strikes.ReleaseSeconds`), then
  `FinishCast`'s wait before she is free (`Strikes.RecoilSeconds`: 1.0 s, "`cast`" above), plus `--cast-overhead`.
- **The first cast** waits before the server starts it (`KillEndsOn.FirstSeconds`, `KillTiming.FirstCastSeconds`):
  - the client's hands wait (`--hands-wait`): `MagicTrackers` `WaitReason` holds a cast until her body's links are
    played. The live log states it on the session line `Cast spell=<id> target=0x<guid>: waits <s> s for her hands to
    come back to Ready` at the first try at a creature (0 when that line is absent). After a walk it is 0.617 s, the
    link from the walk's stop to Ready;
  - the rest of the way to the server's turn order (`--send-wait`): the client's other waits before it sends and the
    way to the server and back. The live log measures it as the `fight <kind>: try` line to the
    `m6-live-position: order: the server turns the mage to <name> 0x<guid>` line, less the hands wait;
  - ACE's turn (`--turn-degrees`): HandleActionCastTargetedSpell (Player_Magic.cs:158-185) turns her and starts the cast
    after `Player.GetRotateDelay` of the angle (Player_Location.cs:801-804, Creature_Navigation.cs:186-193), called on
    her: 0.70 s for 90 degrees at her motion table's turn speed. The log does not hold her heading before the cast (the
    turn order line gives the target's heading by the record, not hers), so the angle is not measured. What the log
    measures is the turn order line to the projectile's `CastSpell ... Confirmed` line less the simulator's windup and
    gesture (`fight-sim cast`): that is the turn and any server tick between, so an angle read back from it is an upper
    bound.
- **The last cast** ends at its strike: its `FinishCast` wait is not counted (`KillTiming.KillSeconds`), and its
  projectile's flight is (`Strikes.FlightSeconds`, `KillTiming.FlightSeconds`). ACE makes the projectile ahead of her by
  the spell's own `CreateOffset`, plus twice her physics radius and twice its own (once each when the cylinder distance is
  under 0.6 m: WorldObject_Magic.cs:1569-1600, `CalculateProjectileOrigins`), at its weenie's `MaximumVelocity`. It
  strikes at the target's radius. The radii are ACE's: hers from her physics object, the creature's from one made on its
  setup at its scale, and the projectile's by `GetProjectileRadius`. `--distance` is the centres' distance, which the
  live log states on the `in flight: <spell> at 0x<guid>, ... (<kind>, <m> m at <speed> m/s)` line.
- **Checked against the live log.** Dora's Flame Bolt V at level 40 (radii 0.48, 0.10 and the Risen Soldier's 0.51 m;
  15 m/s) flies 0.04 s from 1.8 m, 0.11 s from 3.4 m, 0.45 s from 8.5 m, 0.62 s from 11.0 m, 1.58 s from 25.5 m and 2.20 s
  from 34.7 m. The live log's projectile line to the hit or kill line read 0.03 to 0.08, 0.10, 0.48, 0.58 to 0.65, 1.55
  to 1.60 and 2.18 s at those distances (`cache/dora-overnight/gap/parts-8672-40.csv` and `parts-8672-60.csv`).
- **The simulator's kill is a mean.** The flight grows with the distance once she is past contact, so the mean
  distance gives the mean flight; the median gives less where a few kills are far.
- **`kills` for dungeon-fit** runs at contact: the spot ranking adds the last bolt's flight from each spot's own
  distance (`SpotRanking`), and a `--distance` there would count it twice.

**The finishers.** On the client's bolt line, `FightPlan.At` asks the picker again as the target loses health.

- `WarBoltPick.CheaperFinisher` looks for the cheapest known lower bolt whose minimum ordinary damage covers
  the remaining health. It checks casting chance, range and components. A confirmed vulnerability counts only
  if it will still be active when the bolt arrives.
- `WarSpellPicker.Choose` compares the bolt with eligible fire shapes at the target's current distance and health.
  `FightPicker.Decide` scores the result. A streak is offered only as a finisher
  (`WarPickSettings.StreakFinisherFraction`, 15 % of health).
- **The cast** is ACE's strike of that spell (fast cast: the streak's 0.52 s gesture), through the opener when one
  landed.
- **Only shapes of one projectile are thrown.** A volley or a blast throws several, which needs the projectiles' paths
  to the target (`TODO(fight-sim-multi-projectile)`): it is left out of the options and named under `matchup`'s table.
  Live at level 40 she threw 0.65 finishers a kill, streaks, volleys and a blast (`cache/dora-overnight/gap/findings.md`);
  the simulator throws its 0.23 streaks a kill.
- The standalone kill comparison assumes full mana at each decision. Fights with heals pass current mana.
  The separate live `PricedPick` check for affording the way out remains outside the simulator.
- `matchup` prints the shapes the line in hand threw and their casts a kill under the table. The column `s a kill` has
  the shapes and no opener; `s w/ opener` has both.

**The opener.** The live fight may open a target with a vulnerability of her bolt's element when its decider scores it
the faster kill. The simulator plays it in `matchup`'s kill seconds and pick and in `kills` (so `rank` and dungeon-fit
count it), through the client's own functions (`tools/fight-sim/OpenerPick.cs`, ACE's side in `Openers.cs`):

- **The decision.** `FightPicker.Decide` on a snapshot filled as `FightScenario.FillSnapshot` fills it, at each decision
  of a kill until the opener is cast (`FightScenario.PickerDecide`): her current skills and full vitals, the creature's
  maximum health, effective Magic Defense and health-drain resistance from ACE's objects, its health as the kill has
  left it, the bolt in hand (a fire shape's decision is the fire line's bolt's, as the live snapshot's bolt is the line
  in hand), the debuff rows of the client's SpellTable and her book (`FillDebuffBook`).
- **Pricing the attack.** Both forecasts call the live `CombatAttack.Price` and `FightPicker.Decide`.
  They use the bolt's damage distribution, the equipped caster, elemental resistance and the remaining health.
  Projectile flight affects the time to impact. It does not lengthen every cast cycle. The picker weighs the
  bolts saved against the opener's cast, mana and chance of landing. It sees each usable tier of the matching
  vulnerability. The simulator casts the winning tier exactly, even below half health if it still pays.
  When the opener is settled the remaining decisions have no opener.
- **Timing.** A fresh sheet starts with the live fight's initial bolt and opener estimates.
  A measured bolt cycle replaces the estimate as soon as it is available. Only then can an observed opener
  replace its seed (`FightScenario.DebuffCastOnBoltFooting`). Server gesture, recoil, turn and send waits
  still determine elapsed simulation time. They do not count as client observations.
- **Inputs.** Offline forecasts start with full bars, the client's initial mana recovery cost and no incoming
  damage measured. The simulator uses `--distance` for each decision. The planner prices the first attack
  at contact. Live distance, available drains, damage, resource rates and cast measurements can change the choice.
  In the level 20 Abode replay the first Redeemer took plain Flame Bolt IV. After the first bolt cycle
  measurement the picker chose Fire Vulnerability Other IV. The measured opener made it too expensive on
  the next target (`game-console.txt`, 2026-12-21 UTC, 05:49:16.428, 05:49:31.332 and 05:49:43.361).
- **The cast.** The book, cast chance, available components, mana and range restrict the levels before scoring.
  Once a vulnerability lands, each finishing bolt is priced with current mana and the time left on the
  effect at impact. Fizzles and resists share the fight's attempt budget. ACE resolves each cast, its
  cost and its effect. The simulator reads the mana reserve for stamina transfers from the spellbook.
- **Its wait for proof.** The client proves an opener by the server's end of the cast (the `CastSpell ... Sent: ... the
  server ended the cast` line), which ACE sends at `FinishCast`'s end, 1.0 s after the spell takes effect. An opener's
  cast is therefore its windup, its gesture and that 1.0 s, as every cast's is: 3.67 s for Lightning Vulnerability
  Other VI at level 60. Live, its try to its proof took 4.51 s on the Golem; the first cast's waits and turn are the
  rest ("The kill", above). The bolt after it starts with no hands wait and no turn. A landed
  vulnerability is laid on the creature as ACE lays a cast's (`EnchantmentManager.Add`) and her bolt is sampled again
  through it, so the bolts after it strike through its resistance mod.
- **In `matchup`:** the spell table's last column, `s w/ opener`, is each spell's seconds a kill with the opener the
  decider plays before it (its plain seconds when it plays none); the lines under the table name each opener, its casts
  a kill and how often it lands; `her bolt here` reports the live line and the pick on a fresh creature.
- **In the fights with her heals:** each creature's bolt step asks the same decider ("The clock", below).

**The clock.** The fights with her heals (`InFight.Fight`) run from the client's first try to the strike that kills the
last creature, which is what `s to clear` and the measure's live clear seconds both read:

- **Before each cast** the server waits as `FightFacing` says. The fight's first cast waits `--hands-wait` and
  `--send-wait`. Her first cast at a creature turns her through `--turn-degrees`, and a later cast at another creature
  than the one she faces turns her through `--switch-degrees`: a target switch, a drain at another creature, and the bolt
  back. ACE turns her before every targeted cast (`HandleActionCastTargetedSpell`, Player_Magic.cs:158-185,
  `GetRotateDelay`), and starts a cast at herself at once (Player_Magic.cs:151-157).
- **Between a death and the next try** the client adds nothing: it tries the next creature at once, and the server
  starts that cast when `FinishCast` frees her. On Empyrean Ice at level 60 the turn order came 0.035 s after the server
  freed her (69 casts, `packparts-60.txt`). That and the server's tick are `--cast-overhead`: release to release on one target took 3.407 s
  against ACE's 3.30 s cast (35 pairs).
- **The effect** comes at the end of the cast gesture (`Strikes.ReleaseSeconds`): a heal, a drain, a press or an
  opener's enchantment then, and a bolt's damage at its strike, its flight from `--distance` later (`KillEndsOn.Flight`).
  The next cast starts `FinishCast`'s 1.0 s after the release. A creature stops attacking at the strike that kills it.
- **In-flight decisions.** A projectile carries its own expected landed damage until impact.
  The next decision subtracts the estimates for that target only. It can cast again after recoil
  if damage remains and the unanswered-shot limit allows it. Otherwise it checks again at the
  earliest impact. Emergency healing and resource recovery remain available. The sampled damage
  becomes visible at impact.
- **Her vitals at the first try** are `--start-health`, `--start-stamina` and `--start-mana` (default her maxima), or
  with `--starts` the next of a list in turn (`HerFight.StartOf`: fight f takes entry f modulo the list's length). A list
  is played, not its mean. A fight from her maxima never reaches a stamina run-down, so the dance's Revitalize Self
  shows only at the biggest packs: Qwinnie at level 81 against Armored Tusker (`matchup 11540 --her Qwinnie --at-once 4`,
  stamina 392) casts 0.00 Revitalize Self a fight at 1 to 5 on her and 0.01 at 6; with `--start-stamina 100` the same
  command casts 1.00, 1.00, 1.03 and 1.16 at 1 to 4 on her (2026-12-09). The vitals policy's own run-down is proved by
  `PolicyRevitalizeTests`. Her vitals rules have edges: the emergency heals below its line, and a press is cast
  only when its whole give fits her missing mana. Dora's lone Drudge Ravener kills at level 40 show it
  (`b2612031654-02`, the decide line at each first cast, and for the two the emergency opened its potion check's
  health and mana with the vitals policy line's stamina: 141/302/104 at 17:36:07.177 and 125/267/249 at 17:44:53.687):
  from their median start (166 health, 297 stamina, 179 mana) the lone fight plays 0.01 presses, 0.00 stamina drains
  and 0.12 health drains a kill in 10.1 s; from the 10 starts in turn 0.20, 0.23 and 0.57 in 11.9 s (`matchup 1610
  --her-sheet <level-40 sheet> --in-hand fire --distance 5.7 --hands-wait 0.380 --send-wait 0.428 --cast-overhead
  0.175`, with `--start-*` and with `--starts`). Live those kills took 0.30 presses, 0.50 stamina drains and 0.40
  health drains in 15.41 s, and 0.30 openers the simulator does not play ("The opener"). Live
  she starts packs below full: on Empyrean Ice at level 60 the medians at a pull's first try (the vitals policy's line at
  that decision) were health 199, stamina 330, mana 277 of 236, 355 and 376 for the 4-packs (7), 199, 355 and 229 for
  the 3-packs (3), and 224, 355 and 238 for the 2-packs (4).
- **The decider** (`FoeFight.Plan`, `Openers.PlanFor`) is asked at each bolt step at a creature, as `Commands.Kills`
  asks it ("The opener", "The finishers"): the opener until that creature's is settled, each cast settled by the
  fight's tries (`OpenerPick.Step`, `CastAttempt`'s rules), the vulnerability laid on that creature alone through ACE's
  `EnchantmentManager.Add` so her bolts at it strike through it, and the war pick's shapes. `bolts only` asks no decider.
  `matchup --pack` prints the decider's word on a fresh one of each kind; `matchup`, `matchup --pack`, `packs --healed`,
  `kills --healed` and `rank`'s healed columns all play it.
- **The race** (`DeathChance`, `MixedDeathChance`, `ChainTiming`) keeps the same ends: each creature dies at its killing
  strike, and the next one's first cast waits the switch's turn.

**The vitals policy's inputs** are filled as the live fight fills them (`FightScenario.VitalsPolicy.cs`
`TryPolicyFacts`):

- **Each level's seconds** are the ladder's tables (`LadderVitalsPolicy.SelfSeconds`, `OtherSeconds`: the live logs'
  send-to-proof means; the bolt's is the cast cycle meter's seed, `CastCycleMeter.BoltSeedAt`, the row live play reads
  until her casts are measured), not ACE's cast the fight plays. Fed ACE's seconds the policy priced damage at
  0.0238 s a point where the live line read 0.0283 (08:00:59 on Empyrean Ice).
- **The level floor.** A level whose formula's components her pack lacks is not offered (`FightDrain.Fill`'s payable,
  `VitalsMeans.Pick`, `ChooseOpenerLevel`'s `shortOf`): `LevelFloor.ShortOf` over what her pack holds
  (`Player.GetAllPossessions`, by weenie class) on the account's formula. Dora's level-60 pack holds no Iron Scarab, so
  every level II is left out, as live ("Stamina to Mana Self II needs Iron Scarab 689, which the pack does not hold;
  skipped", 07:54:53). With Drain Health Other II offered, the policy's best-priced drain gave 77 and did not fit; live it
  cast Drain Health Other I for its 60 at the last creature of a pack (08:00:59, "the health drain's whole give fits").
  `her means` names the levels left out.

**On Empyrean Ice at level 60** (`matchup --pack 214xN --her-sheet sheet-level-60.json --in-hand bludgeon`, 2,000
fights; live: the run `b2612030744-02-auto-empyrean-ice-propylaeum-5272-1`, its cleared packs, taken apart by
`cache/dora-overnight/gap/py/packparts.py` into `packparts-60.txt` over the measure's engagements, `packs-empyrean-60.csv`). The live inputs are `--distance 2.17` (the mean first
bolt's `in flight` distance, 11 packs), `--hands-wait 0.521` and `--send-wait 0.106` (14 first tries), `--turn-degrees 61`
(the first try to its release, 3.511 s, less those waits, ACE's 2.30 s gesture and the overhead), `--switch-degrees 108`
(the turn order to the release at a new target, 3.216 s, against 2.375 s at the same one: 0.841 s of ACE's turn) and
`--cast-overhead 0.107`, with the start vitals above:

| At once | Before (985a90d1e) | Contact, full | Live inputs, full | Live inputs and start vitals | Live |
|---|---|---|---|---|---|
| 2 | 13.5 s | 12.5 s | 15.0 s | 15.0 s | 14.0 s (4) |
| 3 | 20.2 s | 19.2 s | 22.7 s | 23.5 s | 24.5 s (3) |
| 4 | 27.1 s | 26.3 s | 31.1 s | 33.1 s | 32.3 s (7) |

Her casts a 4-pack fight: 7.8 bolts and 1.9 heals, 1.85 of them health drains (87 % of the heals the emergency's), with
the start vitals; 8.0 bolts and 0.79 health drains from full; no press, stamina drain, opener or war shape in either. Live: 7.57 bolts, 0.71 health drains, 0.14 Heal Self, 0.14
Stamina to Mana, 0.14 Revitalize Self and 0.14 openers. Two causes are named, not modelled:

- **Arrival.** Every creature attacks from the first second, where live the four first swung 1.4 to 12.8 s after the
  first try (1.71 a 4-pack more than 5 s after it). Her lowest health in a 4-pack is 137 offline with the start vitals
  and 157 live (mean of 7; least 137), so the emergency's line (60 %, 142) drains more often. The client's doomed skip,
  its switch to another creature when the bolt in flight is expected to kill a target that is not attacking her yet,
  is part of arrival: 0.57 switches a 4-pack live.
- **One distance for every decision.** The decider opens no Olthoi Soldier at 2.17 m; live it opened one of 7 4-packs
  at its first target, 13.4 m away (08:00:36).

The race and "ALL IN" keep the fastest killer of all her spells, the cap aside: a ceiling, not her play.

**What ACE plays.** Her bolt's damage is drawn from ACE's sampled strikes (as the race draws it), through the opener
on that creature once it landed. A heal, a drain, a press is `TryCastSpell` on her and on the creature with their vitals
set to the fight's, at the end of its gesture: a drain takes its share of what its target holds then. Every cast's mana is ACE's `CalculateManaUsage` (Mana Conversion rolled; a fizzle 5; a cost
over the mana held is refused, as the server refuses it). Her regeneration is ACE's `VitalHeartBeat` on her every 5 s
(from a random phase); each creature regains health and stamina every 5 s. The creatures' attacks are the race's
sampled fights (`Blows.Sample`) landing at their own times until the creature falls; past a sampled fight's end the
creature goes on with the second half of another (its opening, a caster's mana among it, is not played twice). The sample is
`--seconds` over `--fight-seconds` (60000 / 60: 1000 fights by default) over 20 spawns, each wielding what ACE rolled for
it ("The samples", below). Every
melee or missile attack thrown at her costs a point of stamina (`Player_Combat.cs`: an evade is spared it at
Endurance's chance when her defence is trained). Cast times are the server's (`fight-sim cast`), plus
`--cast-overhead`.

**A difference from the live fight, named.** The vitals policy's seconds a kill are left unmeasured (its seed: a fresh
pull), and its "damage a second over the fight" is this pull's own: at a long hunt's later pulls the client's mean
includes walking and looting and is lower (live on Empyrean Ice: a kill 19.1 s, incoming 1.3 a second, 08:00:59), so
its health floor sits lower there.

**The tables.** `matchup` prints, for one to six on her (and `--at-once N`): dies, out of mana, stalled, her lowest
health (the mean over every fight, a death counted 0, and the 10th percentile), the heals she casts, the mana her casts
cost and the seconds to clear (won fights); then the casts a fight by kind (two decimals each), and when she runs out,
when and with how many killed. `bolts only` is the same engine with no heal, no fill and no mana count: the race's model played again, a
check of the engine (it reads a few points under the race: she regenerates, the race does not).

**First readings (2026-11-19, Winnie at level 8: health 39, mana 160, stamina 63, no Mana Conversion; 2,000 fights a
row).** The death chance the race gave is mostly gone with her heals; what is left is mana:

| Command | On her | Race, no healing: dies | With her heals: dies / out of mana | Lowest health mean / 10th pct |
|---|---|---|---|---|
| `matchup 11 --her Winnie` (Male Tusker) | 4 / 6 | 44.3% / 100% | 0.0% / 37.3%; 0.7% / 99.3% | 19.4 / 15; 15.4 / 9 |
| `matchup 22510 --her Winnie` (Tusker Kin, level 20) | 4 / 6 | 8.4% / 55.6% | 1.7% / 0.0%; 12.4% / 1.1% | 21.4 / 10; 13.2 / 0 |
| `matchup 22509 --her Winnie` (Tusker Kin, level 15) | 6 | 0.0% | 0.0% / 0.0% | 36.5 / 34 |
| `matchup 236 --her Winnie` (Female Tusker) | 4 / 6 | 23.4% / 99.8% | 0.0% / 16.3%; 0.3% / 99.6% | 20.6 / 16; 17.1 / 12 |
| `matchup --pack "11x3,22510x2,236x1" --her Winnie` (the Tusker Retreat's six) | 6 | bolts only 92.6% | 1.0% / 94.2% | 15.9 / 9 |

- **Where the mana goes.** Against the Retreat's six her casts cost 418.7 mana a fight on her 160; she runs out at 58.7 s
  with 3.2 of the 6 dead. The vitals policy's health floor (the biggest hit and the burst over a bolt and a drain) sits
  at 38 of her 39 health with five or six on her, so it drains between nearly every bolt, and its presses and stamina
  drains (12.1 and 6.1 a fight) feed that. With its fills left out (`no fills`: the emergency's heals and the bolt) she
  dies in 1.9%, runs out in 50.4%, at 28.5 s with 4.9 dead, on 165.5 mana: the hand count of about 178 mana against her
  160. The policy's fills cost her more than they give at this level and pack size: a finding about the policy, not
  the simulator. Fixed on `m6/heal-spend` (M6 heal spend, the rule in [session.md](session.md) section 119): the same
  command reads 199.8 mana, 33.5 s and 86.2% out of mana (the mean of four runs: 427.4, 77.6 and 91.9% before), and
  the Retreat's six at run 5's level-10 bars 293.7 mana and 43.6 s (387.0 and 60.5 before); no row of section 119's
  table dies or runs out of mana more often beyond its run-to-run band (the closest, the Tusker Cave's five: out of mana
  in 32 against 36 fights of 8,000).
- **The rank** (`rank --her Winnie --min-level 5 --max-level 40`): the Tusker Retreat 0x5C49 (pack 6.3) dies pack 69.9%
  with no healing, 5.2% with her heals, out of mana 34.8%; the Tusker Lodge 0x5749 (57 Male Tuskers, pack 8.9) 99.7%,
  0.5% and 74.8%. Live, run 5 hunted the Lodge at levels 15 to 20 with 0 deaths and her lowest health 49%: the race's
  100% there is the no-heal model's, and the fights with her heals do not kill her.
- **The Holding's approach, a sanity check only.** The level-77 climber of the two deaths (2026-11-15 04:13 and 06:17,
  `cache/m6/takeover/notes.md`) no longer exists: the climber was rebuilt, so those fights cannot be played again. On
  the saved characters, `matchup --pack ... --her "BSD Mage"` (level 127, health 222): an Infected Assailer 27800 with an
  Iron Spined Chittick 22506 kills her in 48.5% of fights with her heals (96.7% bolts only); two Assailers and a
  Chittick in 77.9%; an Assailer with a Reaper 27504 in 100% (the Reaper takes 35.85 health a second from her). The
  fights with her heals agree with the live deaths that these packs kill a healing mage. `Lifestone Throwaway`
  (level 68) dies to every one of them before her first cast ends: she wears nothing that stops an Assailer's acid
  (196 health a second on her), so she says nothing about the climber.
- **Run to run.** ACE's own random rolls are not seeded, so the race's sampled attacks move between runs: Male Tusker,
  four on her, read 27.2% and 44.3% no-heal in two runs of the same command. Read a verdict near a cliff as a band.

**What is not played** (printed under every table): the finishing bolt over the emergency's heal
(`FightScenario.Emergency.cs` `FinishStep`: one attacker about to die, `TODO(fight-sim-finishing-bolt)`); the drain
rule behind an emergency set aside after five casts that did not land; health and mana potions; the way out's mana
reserve and the leave itself; the buffs' upkeep; the components' level floor; the mana order's own steps after a
Revitalize Self and at the vitals policy's hand-over under the mana floor (`ManaOrder.Decide`: its refill under
`--fight-stamina-full` and its dance; here the vitals policy casts every Revitalize Self, `VitalsMove.Revitalize`, the
next step is the policy's again, and its hand-over is the bolt; [session.md](session.md) section 119); the fight picker's debuffs and its Drain Health Other as an attack (`FightPicker`:
the drain goes only when its whole give fits her missing health, [session.md](session.md) section 126; here the drains
are the emergency's and the vitals policy's alone); walking and arrival (every creature attacks from the first second, so the doomed skip's switch is not played); war shapes of several projectiles (`TODO(fight-sim-multi-projectile)`); the time between pulls, where the pull's
rest and dance pay back what a fight ended without (`TODO(fight-sim-between-pulls)`: a rule that moves fills out of a
fight shows its saving here and not its cost there).

## The swing

A character who holds a melee weapon and no caster swings it (`tools/fight-sim/Swings.cs`). `her`, `matchup` (with
`--pack` too), `rank`, `kills` and `packs` then give his swings in place of bolts, with no option to ask for it.

**What ACE works out.** Each of these is the return of ACE's own function on the real objects:

- **The strike** is `DamageEvent.CalculateDamage` with the player as the attacker and the creature as the defender:
  - the evade roll: his attack skill with the weapon's attack bonus, against the creature's Melee Defense;
  - the weapon's damage, then his attribute (`GetAttributeMod`), the power (`Player_Combat.cs` `GetPowerMod`: the
    power + 0.5) and the critical roll;
  - the body part that the height can hit, its armour, the creature's shield and its resistance.
- **The kind of swing** follows from the weapon, the stance and the power: the attack type (`WorldObject_Weapon.cs`
  `GetAttackType`), the damage type (`Player_Combat.cs` `GetDamageType`) and the animation (`Player_Melee.cs`
  `GetSwingAnimation`). A sword that slashes and pierces thrusts for pierce under power 0.33 and slashes from there
  on. Beside a shield, a weapon with a double thrust thrusts twice from 0.33 on, and under it too when it has no single
  thrust. One with a single thrust and a double slash alone thrusts once at every power.
- **The time of a swing**, from its start to the next one's, is the animation and then the power bar.
  - The animation's length is `MotionTable.GetAnimationLength` at the speed his Quickness and the weapon's time give
    (`Creature_Combat.cs` `GetAnimSpeed`). Its strikes fall at its attack frames (`GetAttackFrames`).
  - The bar's refill is the power in seconds, a fifth less with two weapons (`Player_Melee.cs` `Attack`).
- **The stamina of a swing** comes from the power's range and the burden in both his hands (`GetAttackStamina`,
  `StaminaTable.cs`). A heavy shield can double it.
- **His shield** takes its part of every attack from in front of him (`Creature_Combat.cs` `GetShieldMod`). His Shield
  skill caps its armour level: the whole skill when it is specialized, else half of it.
- **Auras and masteries** stood on him by `--enchant` count in all of this, because ACE reads them off the objects:
  Blood Drinker in the damage, Heart Seeker and the weapon's mastery in the evade roll, Swift Killer in the speed,
  Defender in his Melee Defense.

**What the tool plays around it**, in the order of `Player_Melee.cs` `HandleActionTargetedMeleeAttack` and `Attack`:

- **Three powers at each height:** 0.32, 0.65 and 1.00, the top of each of ACE's ranges (`GetPowerRange`: low under
  0.33, medium under 0.66). More power in the same range costs no more stamina, and it pays while the animation lasts
  over half a second.
- **Two marks.** `*` is the swing with the most damage a second. `+` is the one that costs the least stamina of those
  the best beats by under 12 %; no `+` means none is cheaper. The 12 % is Lifestone's own figure. `rank`, `kills` and
  `packs` fight with the `*` swing. Which swing he uses in play is the client's rule, not this tool's.
- **World passes.** A wait in ACE ends on a pass of its world loop, and it makes at most 60 a second
  (`WorldManager.cs` `UpdateWorld`). So the wait for each strike, for the animation's end and for the bar each end on
  the first pass at or past them. `her` prints the swing with the passes and without them (`untimed`).
- **Where they stand.** ACE reads two directions from their places and never the distance: which side of the creature
  he strikes, for the body part (`WorldObject.cs` `GetRelativeDir`), and whether an attacker is in front of a shield.
  The tool puts the creature a metre ahead of him and turned to him. Half of his strikes come from a centimetre to one
  side of its heading and half from the other, since each side has its own table of body parts.
- **The sample.** ACE's evade chance is read off one strike at each of the creature's 20 spawns. The rest are made
  with Overpower, which passes ACE's evade roll by and changes nothing else, so all `--casts` strikes land. Every
  height and power meets the same rolls: two swings differ by what they do and not by their draws.
- **The attacks on him** are sampled as those on a caster are, with his stamina full and again at 0. With Recklessness
  trained they are sampled a third time, with a power it counts at on his bar: ACE adds it to the hits on him as it
  does to his own (`Player_Combat.cs` `GetRecklessnessMod`). A fight reads the sample that fits the swing he is using
  and the stamina he has.
- **His stamina** pays for each swing as it starts, 1 for each hit on him and 1 for each evade that his Endurance does
  not spare (`Player_Combat.cs` `TakeDamage`, `OnEvade`). At 0 ACE reads his power and his Melee and Missile Defense as
  0, and the fight goes on with samples taken that way.
- **His heartbeat**, every 5 s, gives him health and stamina back at the rate of a combat mode (`Creature_Vitals.cs`
  `VitalHeartBeat`).
- **The race** has no heals. He kills the creatures one after another, and each attacks him from the first second
  until it falls. Each regains health at its own heartbeat. He dies when his health runs out before the last one falls.
  The health lost is what their attacks took, with his regeneration not taken off. After a kill he waits out the
  animation and the bar before he swings at the next. His first swing starts at once, after `--hands-wait`,
  `--send-wait` and the turn of `--turn-degrees`: he comes rested, so the last refill is over (`NextRefillTime`), and
  ACE takes the power as the client sends it.

**In the files.** `kills` and `packs` keep every field of a caster's file, so dungeon-fit and the dungeon maps read
them as they are. A field that only a bolt or a heal fills is null. So is each figure of a kill for a creature he does
not kill, and `swing_lands` when no swing of his hurts it. `swings.null_fields` gives the reason for each. `reach_m`
is the 4.0 m within which ACE starts a swing with no walk when nothing is between them (`Player_Melee.cs`
`StickyDistance`). His own fields come last in a row: `swing`, `swing_lands`, `melee_defense`, `swings_per_kill`,
`stamina_per_kill` and `swing_recovery_s`.

**What is not played** (printed under every report, each gap that applies to him):

- his heals, so every death chance of his is that of a man who never heals (`TODO(fight-sim-swing-heals)`): the fights
  with heals are the client's casting rules, and it has none for a swordsman;
- an attacker behind him, where his shield does not count (`TODO(fight-sim-swing-behind)`);
- fists and kicks: a character with an empty main hand gets the caster's report, under a line that says so
  (`TODO(fight-sim-swing-unarmed)`);
- his run to a creature (`TODO(fight-sim-swing-approach)`);
- a creature's debuffs on him, in his own swings (`TODO(fight-sim-swing-debuffed)`): they count in its attacks on him
  only. `matchup` and `kills` say it at each creature that lays one, `rank` and `packs` once for all of them;
- the swings of a second weapon (`TODO(fight-sim-swing-dual-wield)`), the other targets of a cleaving one
  (`TODO(fight-sim-swing-cleave)`), the spells cast on a strike (`TODO(fight-sim-swing-procs)`) and Dirty Fighting
  (`TODO(fight-sim-swing-dirty-fighting)`).

First use (2026-12-23): the Holtburg Brawler set to a level 40 swordsman's sheet, with the Academy Dirk (12750), a
Round Shield (93), the Pathwarden plate and the buff bot's sword round, against the Tusker Guard (1629). A thrust low
at 0.32 lands 88.2 % and does 42.62 damage a second, 9.3 s a kill; its plain hits are 46.3 on average. The same thrust
high does 23.54, because the Guard's legs and feet wear less armour than its head and body. A full slash low does 27.28.

## The bestiary

`bestiary` writes the client's creature tables again from the world database (M6 item 16,
[automation-engine.md](automation-engine.md) section 2.1). The first three tables under
`src\Lifestone.Client\Session\Grounds\` (`creatures.json`, `creature-resists.json`, `creature-skills.json`) were first
made by one-off SELECTs, quoted in each table's `sources` header; this command is the script that makes them. The
fourth, `creature-behaviour.json` (E1d), was made by this command from the start.

The fifth, `creature-arms.json`, is what the rating reads of a creature beyond its own row ([rating.md](rating.md),
section 3), made by this command:

- **`arms`:** every outcome of what a creature holds once ACE has built it, each with its chance. ACE's rolls are
  worked out as their distribution, with no draw (`tools\fight-sim\BestiaryArms.cs`): the create list's treasure rows
  (`Creature.CreateListSelect`), the wielded treasure's sets and sub sets (`WorldObject.GenerateWieldedTreasureSets`)
  and the two picks of what to wield (`Creature.EquipInventoryItems`, `SelectWieldedWeapons`,
  `WieldedLocationIsAvailable`).
- **`weapons`:** each weapon and ammunition of an outcome, with what ACE's damage reads of it. Those weapons'
  WeaponSkill rows are in `creature-skills.json`'s `weapons` too.
- **`ratings`**, **`untyped_parts`**, **`spell_facts`:** a creature's own DamageRating, CritRating, CritDamageRating,
  armour cleaving and passing of shields (`ignore_shield`, a weapon's too); the creatures with an attacking body part of no damage type; what each spell of a creature's
  book changes or transfers, with what the dats say of its cast (cast on the caster, school, category, power, mana,
  resistable).
- **`worn`**, **`worn_spells`:** every outcome of a creature's arms with the spells its items cast on it as ACE
  builds it, and what each of those spells changes ([rating.md](rating.md), section 3, "The spells of its items").
  `rate-check` proves it: each kind's health, Magic Defense and resistances beside the creature ACE built.
- **`--arms-check <n>`** proves `arms` against ACE: it builds every creature of the table `n` times with ACE's own
  factory and names each outcome whose share is over 4 standard errors from the table's chance. ACE keeps what it
  builds in memory (about 4 GB at 100 builds each), so `n` is 200 at most.

The sixth, `creature-armour.json`, is what ACE reads of a creature when a player's melee or missile strike lands on it,
made by this command (`tools\fight-sim\BestiaryArmour.cs`) and read by the choice of a swing ([hazzard.md](hazzard.md),
"How he fights"):

- **`bodies`:** each distinct body once: its parts, each with its base armour and its twelve weights, a height and a
  side each. ACE picks the part by the weights alone (`BodyPartTable.RollBodyPart`). A height and side with no weight
  is a strike ACE counts as evaded.
- **`versus`:** each distinct set of what a creature multiplies its base armour by, a damage type each
  (`Creature_BodyPart.GetEffectiveArmorVsType`). A part's own `armor_Vs_*` columns are only shown in an appraisal, and
  the table leaves them out.
- **`creatures`:** each creature's body and set, by number, its Melee Defense row, its three resist ratings, and
  `gear`: what its build may hold or wear that a strike also reads beside its body.
- **`held`:** the most that gear does, for a creature that wears no armour and whose items change nothing else a strike
  reads: the level of its shield by damage type, with the shield's own enchantments, what its items add to its Melee
  Defense, and what its weapon multiplies that by. A creature's Shield skill may count its shield for less.

```powershell
pwsh -File tools\fight-sim.ps1 bestiary                  # write the tables under cache\fight-sim\bestiary\
pwsh -File tools\fight-sim.ps1 bestiary --check          # write them, then compare each with the tracked table
pwsh -File tools\fight-sim.ps1 bestiary --columns        # list every table's columns: source and default; reads nothing
pwsh -File tools\fight-sim.ps1 bestiary --weenie 20,181  # what the tables read of these weenie classes; writes nothing
pwsh -File tools\fight-sim.ps1 bestiary --arms-check 100 # build each creature of the arms table 100 times with ACE and compare
```

- **What it reads:** the world database through ACE's own models, queries only (`BestiaryWorld.Read`):
  - every weenie's type;
  - of every weenie, the properties the columns name (int, float, bool, data id, string, attribute, vital, skill);
  - of the creature weenies (`weenie.type` 10, Creature, and 15, Cow), the body parts, the create lists and the spell
    books;
  - the spell table.

  It builds no server object and reads no dat. A second row for one weenie and property stops the run.
- **What it writes:** `creatures.json`, `creature-resists.json`, `creature-skills.json`, `creature-behaviour.json`,
  `creature-arms.json` and `creature-armour.json` under `cache\fight-sim\bestiary\` of the checkout it runs in, each in
  the tracked table's layout to the byte. Nowhere else.
- **`creature-behaviour.json`** (E1d) has one row a creature weenie: its kind of creature, its body's setup and scale,
  how near it sees and hears, its tolerance, targeting tactic, friend and foe, the start and ranks of its stamina and
  mana, its three regeneration rates and the seconds of the heartbeat they are given at (E1e: `heartbeat_interval`, ACE's
  5 where the weenie states none), whether its casts spend mana, what a stamina or a mana drain takes of it, its Run
  skill's row, the experience of its kill, whether ACE lets it be attacked (`attackable`) and whether its attacks pass
  her life magic and her armour's magic (`ignore_magic_resist`, `ignore_magic_armor`).
  - A weenie without a property holds what ACE gives such a creature, and the column's line names the file and line of
    ACE's source that says so (`bestiary --columns`); -1 where ACE holds no value.
  - A value ACE computes from several rows is not stored. The client's reader computes maximum stamina, maximum mana
    and the Run skill from the table's terms and the attributes `creatures.json` holds
    (`Session\Grounds\CreatureBehaviour.cs`).
  - The proof of the reader is ACE's own objects: `creature <wcid>` prints the server's stamina, mana, Run, scale,
    ranges, tolerance and experience, and `CreatureBehaviourTests` pins fifteen kinds of them against the record.
- **The column lists** are one file, `tools\fight-sim\BestiaryTables.cs`. A column is one line: its name, its source
  table, the property by its name and number in ACE's enum, and what it prints where the database has no row.
  - A new column is a line there; a new table is a column list and a `TableFile`.
  - Every name and number is checked against the ACE build at each run (`BestiaryWorld.VerifyNames`): a property the
    list misnames or misnumbers stops the run before anything is written.
  - A column whose default is ACE's own says where ACE's source states it (`Column.Ace`), and the line is printed
    after the default.
  - The picks a creature's attack columns read (the wielded weapon that hits hardest, the earliest wielded launcher,
    the hardest ammunition, the body part that hits hardest) are in `BestiaryRows.cs`, each beside the clause of the
    first SELECT it follows.
- **The `sources` header** is not data. Each of the first three tables and `creature-armour.json` carries the header of
  the tracked table, byte for byte, so the prose is kept once. The others state their own (`TableFile.StatedSources`):
  `creature-behaviour.json`'s is built in `BestiaryTables.cs` from what was read, the date (`BehaviourRead`, which a
  refresh moves) and every column's own line.
- **`--weenie`** answers "why is this weenie in a table, or not": its `weenie.type` by ACE's name, whether each table
  of creature rows has a row for it, and what the columns read of it either way.
- **The scope** is one list, `AceIds.CreatureTypes` in `BestiaryRows.cs`: the weenie types whose weenies are "creature
  weenies" in every table. ACE builds six weenie types as a Creature or a subclass of it
  (`WorldObjectFactory.cs:49-52, 57-58, 69-70, 127-130`). The tables take two: `weenie.type` 10 (Creature) and, from
  M6 item 16 E1e, 15 (Cow: the Low B belt's cattle), the types a generator places as a creature a player can fight.
  The other four are in `AceIds.LeftOut`, each with why: Vendor, GamePiece, Pet and CombatPet. Every run prints one
  line with how many weenies each type has and, for a type left out, its lowest weenie class. `creature` and `matchup`
  find the same two types; `rank` and its census still count `weenie.type` 10 alone (`TODO(fight-sim-rank-cattle)`).
- **`--check`** prints one verdict a table and ends with exit code 1 when one differs:
  - `identical (byte for byte, N bytes)`;
  - `identical as JSON`, with the first byte that differs;
  - `DIFFERENT`: for each member, how many weenie classes differ, the fields that differ, and the first ten with both
    values.
- **Refreshing the tracked tables** is a lead's step, after a world database update or a new column:
  1. `bestiary --check`, and read the differences: each is a changed row of the world database or a changed column.
  2. Copy the tables from `cache\fight-sim\bestiary\` over those in `src\Lifestone.Client\Session\Grounds\`.
  3. Where a column was added, edit the table's `sources` header in the copy (or state it in `BestiaryTables.cs`).
  4. `bestiary --check` again: `identical`. Run the default tests, and commit the tables with the differences in the
     message.
- **Tests:** `BestiaryGeneratorTests` proves the column lists, the picks, the writer and the check with no database (the
  tool's plain files are compiled into `Lifestone.Client.Tests` too). `BestiaryParityRunTests` runs `bestiary --check`
  itself; it is `Tier=Tool`, a lead-run command.

Parity when the generator was written (2026-11-17, `bestiary --check`): the three tables are identical byte for byte
(7,831 creatures and 1,140 spells; 6,451 resistance rows; 5,912 skill rows and 317 weapons). With E1d the check reads
`4 of 4 tables identical`: `creature-behaviour.json` has 7,831 rows. With E1e's cattle (2026-11-17): 7,848 creatures and
1,141 spells; 6,468 resistance rows; 5,929 skill rows and 317 weapons; 7,848 behaviour rows. The refresh added 17 rows
to each table and one spell, and changed no other row (`bestiary --check` before it: `0 with a different row, 17 only
generated, 0 only tracked` for each). The heartbeat's column then added one cell to each of the 7,848 behaviour rows and
changed no other cell. The three columns of 2026-11-30 (`attackable`, `ignore_magic_resist`, `ignore_magic_armor`)
added three cells to each behaviour row and changed no other cell, and the other three tables are identical byte for
byte: 3,476 rows are not attackable, 85 pass her life magic and 62 her armour's magic, each the count of a SELECT over
`weenie_properties_bool` types 19, 65 and 66.

## How far to trust it

Checked against the live log of 2026-11-15 (the Tusker Quarters, Tusker Slaves, the character at level 69 to 71):

| What | Simulated | Measured live |
|---|---|---|
| Her bolt's plain hit, least to most | 138 to 221 | 138 to 221 |
| Her bolt lands | 98.9% | 98.7% |
| A Slave's plain hit on her chest, mean | 1.47 | 1.46 |
| On her lower leg | 2.55 | 2.54 |
| On her head | 2.02 | 2.08 |
| On her foot | 1.94 | 1.90 |
| On her upper arm | 1.47 | 1.50 |
| Critical share of its hits | 10.3% | 10.5% |
| Its critical hits, least to most | 4 to 8 | 4 to 8 |
| One bolt cycle | 3.36 s (the server's minimum) | 3.56 s mean (the client's loop adds 0.2 s) |
| Drain Health Other I on a Slave | +60 health | +60 in 173 of 181 casts |
| Stamina to Mana Self VI, mana gained for stamina spent | 1.50 | 1.50 |
| How many Slaves come at once | 5.4 (the alert rule on the placements) | five on her (13:20 UTC) |

One difference is the log's, not the simulator's: the game prints no damage line for a killing blow, so the log
under-counts big hits and criticals. Her bolts are critical 5.2% of the time; the log shows 2.5%, and the simulator
predicts 3.0% for the hits that are printed.

### The swing against life

Two gate characters swing a mace and have logs to set beside the simulator. The swing's time is the Holtburg Hunter's
(`cache/m4/1-2/capture-run1.log`, from one 0x01B8 event to the next, and from his motion's 0xF74C to the strike's 0x01B1
or 0x01AD): medium height, power 0.5, Quickness 10, a weapon time of 40. The hits are 30 kills of level 8 to 20
creatures by the Holtburg Brawler at level 40 (`cache/gate`, runs `g2`, `g3` and `g4`). The misses are of every hunt in
`cache/gate` and `cache/m4` whose log names its creatures:

| What | Simulated | Measured live |
|---|---|---|
| From one swing's start to the next's | 2.400 s | 2.387, 2.403 and 2.417 s |
| The strike, after the swing's start | 0.617 s | 0.611 to 0.629 s |
| Mean hit, the lethal one left out | 12.98 | 12.67 (93 hits) |
| Hits before the lethal one, 30 kills | 87.4 ± 4.6 | 93 |
| Critical hits among them | 5.0 | 5 |
| Misses in 733 swings | 2.7 to 4.3 | 4 |

No logged hit was outside the simulator's range for its creature. The creatures of those hunts were all struck 95 to
100 % of the time, so a low chance to land has no live check yet, and neither has a sword, a thrust, a shield or an
aura.

### Damage on her as the measure reads it

Dora's measure reads a creature's damage on her from the log over spans that start on its first hit and end at its
death, the first hit left out (`live_dmg_s`, [session.md](session.md) section 221, "Damage on her over all the
kills"). A span of a kill in a pack is still one creature's time on her: it starts on the first hit of its name after
its own guid's first attack at her, and its pack's other creatures have spans of their own, so the simulator reads each
span as one creature fought from contact. A span that starts on an attack
holds, on average, half an attack interval less than its seconds. Her kills last a few of the creature's attacks, so
that reading sits under the creature's rate in contact, which is what `all together` prints. With `--contact-spans`,
`matchup` reads its own sample the same way (`MeasuredDamage.cs`). In each sampled fight it starts at the first damage
line and counts the damage after it over each span. A damage line is a physical attack that struck (ACE prints one for
0 too) or a spell's damage; an evade, a resisted spell and a debuff print none. A live kill's debuffs stay on her, so the
reading uses the fights with its debuffs staying when it casts any. The measure passes the spans and judges `live_dmg_s`
against this reading; its lone kills' spans alone give `sim_dmg_s_1_alone` beside `live_dmg_s_alone`.

Checked against Dora's batches of 2026-12-03 at levels 40 to 100 (`cache/dora-overnight`, the kinds the join judged
on damage). Each live attack order is the server's movement order for that creature: `sticky` to her for a swing
(`Monster_Melee.cs` MeleeAttack's `stick_to_object`), `CastSpell` (0xD3) for a cast. The pieces of its damage match
the sample:

| Level, kind (weenie) | Attacks a minute, live / sample | Lands | Mean hit | `live_dmg_s` | `all together` | As the measure reads it |
|---|---|---|---|---|---|---|
| 40 Olthoi Soldier (214) | 34.1 / 33.8 | 100 / 100 % | 1.80 / 2.59 | 1.13 | 1.45 | 1.28 |
| 40 Drudge Ravener (1610) | 33.3 / 29.5 | 97 / 100 % | 2.97 / 2.69 | 1.20 | 1.79 | 1.60 |
| 40 Mosswart Muck Stalker (27864) | 46.1 / 45.1 | 100 / 100 % | 2.71 / 2.62 | 1.80 | 1.97 | 1.80 |
| 60 Olthoi Soldier (214) | 33.1 / 33.9 | 100 / 100 % | 1.80 / 1.76 | 0.82 | 0.99 | 0.84 |
| 60 Nubilous Golem (23082) | 20.5 / 21.2 | 94 / 93 % | 2.17 / 2.54 | 0.53 | 0.77 | 0.56 |
| 80 Drudge Ballast (30647) | 38.8 / 39.9 | 100 / 100 % | 2.90 / 3.05 | 1.52 | 2.00 | 1.88 |
| 80 Armored Tusker (11540) | 23.9 / 25.5 | 100 / 99 % | 3.95 / 4.67 | 1.43 | 1.96 | 1.63 |
| 80 Olthoi Soldier (214) | 36.4 / 33.8 | 100 / 100 % | 1.43 / 1.64 | 0.78 | 0.92 | 0.73 |
| 100 Enku Zefir (11534) | 33.0 / 34.5 | 100 / 100 % | 4.19 / 3.88 | 2.95 | 3.17 | 2.70 |

Live attacks a minute are 60 over the mean gap between one creature's attack orders in its kills one at a time; the
sample's are every attack of its table, spells and self-buffs in. The mean hit counts every landed blow, a hit for 0
among them. The last three columns are the measure's join of those batches with this reading.

What was left was the count. A kind's one-at-a-time kills hold a few dozen of its blows, and a spell hit of 30 or more
moves its live figure by a quarter: the join of `cache/dora-overnight/remeasure-8` judged five of its six damage misses
on 3 to 15 lone kills of kinds she killed 21 to 39 times (Olthoi Soldier (29956) at level 40 on
`auto-crater-lair-018c`: 3 lone of 21, live 0.75 against 1.24). So the measure now reads `live_dmg_s` over all of a
kind's kills in contact, alone and in packs, and passes those spans ([session.md](session.md) section 221, "Damage on
her over all the kills"). Her sheet's banes were not the gap: ACE's `AddEnchantmentResult.SetStackType` reports
Surpassed before Refresh, and every level-40 run logged "You cast Acid Bane V on Pathwarden Robe, refreshing Acid Bane
V" from 16:58 UTC on, so she wore the level-V banes `sheet-level-40.json` holds.

### The samples

Every figure the tool prints is a sample of ACE's own rolls. A sample is the same in every run, and big enough that
another draw moves a pack's verdict little more than its fights' count allows.
- **Seeded.** ACE draws every roll from one unseeded `Random` per thread (`ThreadSafeRandom`). The tool seeds it
  (`AceRandom.cs`): from the creature's weenie each time one is built, and from the run's seed at each run of fights.
  So a creature's figures depend on it and on her, not on what the process worked out before it or on how dungeon-fit
  split the work. A start-up check proves that one seed repeats its rolls, else the tool stops.
- **Over many spawns.** ACE rolls a spawn's wielded treasure as it builds it. An Augmented Tumerok (10807), for one,
  holds nothing, a Heavy Crossbow, a Yumi or a melee weapon. Each creature's attacks are sampled over 20 spawns
  (`Blows.Spawns`), each its own roll, and matchup's notes name what they held. Her bolts, its health and its defences
  are worked out on the first spawn. A swordsman's strikes are sampled on all 20.
- **`--seed N`** draws every sample again, for measuring how far a figure moves with its draw.
- **A kind of few outcomes moves most with the draw.** On Dora's level 100 build (2026-12-06), a Raider Juggernaut
  (36836) read 23.73 to 38.45 a second over seeds 0 to 7. Seed 0's 20 spawns held an axe 11 times and nothing 3 times,
  where `creature-arms.json` gives 0.291 and 0.288 ([rating.md](rating.md), "Accuracy", "Wielded treasure"). Set the
  rating beside the mean of several seeds, not beside one.

Before 2026-11-22 every sample was unseeded and drawn from one spawn over 100 fights. Measured that day, with
`fight-sim packs --healed --healed-fights 2000` under four seeds (0 to 3), on her saved sheet with its debuffs off and
on two builds at 73 on their own buffs:

| Pack | One spawn, unseeded, 100 fights (four processes) | 20 spawns, 100 fights | 20 spawns, 1000 fights |
|---|---|---|---|
| 10-Endurance build, 9 Augmented Tumerok (10807) | 0.9%, 14.3%, 32.5%, 38.1% | 38.4% to 46.3% | 36.8% to 42.5% |
| Her build, 1 Ascendant and 4 Augmented Tumerok (10806, 10807) | | 0.15% to 0.8% | 0.35% to 0.8% |
| Her sheet, a Grievver, a Shadow and a Virindi statue (19267, 19270, 19273) | | 3.0% to 4.95% | 4.0% to 5.4% |

- One spawn was the most of it. The Tumerok's single spawn wielded nothing under one seed and a Yumi under the other
  three, and the verdict followed it.
- The default is 1000 fights. A packs worker of 150 creatures took 45 s and 750 MB at 1000 fights, against 30 s and
  397 MB at 100.
- What is left is the fights' own count: at 200 fights a pack, a verdict near the bar of 1 in 100 is a 200-fight
  sample, the same in every run of the same sheet.

**Corrected 2026-11-18 (M6 16 E5e3): her combat mode.** The mode ACE's combat code reads is the creature's own
`CombatMode`, which a constructor leaves at NonCombat; the tool set only the property of the same name. In NonCombat
her caster's Mana Conversion bonus and its melee defence bonus are not hers (`WorldObject_Weapon.cs` 86-90 and 241), so
every mana cost before that date was computed without the caster's bonus: against a Tusker Slave with the Piercing
Sceptre (her Mana Conversion x1.1232 with her Hermetic Link) the fire line's level VII read 25.2 mana a kill and now
reads 19.9. Hit sizes and kill times did not change. The rows of the table above were taken before the correction;
none of them is a mana cost of a war spell or an evade.

**Corrected 2026-11-19: a creature's dispel outlived its fights.** `Blows.Sample` took off what a creature laid on her
between its sampled fights but did not put back what it took off: a dispel (cast through `TryCastSpell` whether or not
its debuffs stay) left her unbuffed for every later fight of that sampling and, in `rank`, for every later creature.
In `rank --her Winnie --min-level 5 --max-level 40` the Tumerok North Vanguard Leader (9145) took her 35 enchantments to
6, her health from 39 to 26, her stamina from 63 to 38 and her mana from 160 to 135, and every creature ranked after it
met that her (the rank's header read "from full health (26)"). The restore now puts the taken entries back as ACE adds
one, and `rank` names any change to her that outlives a creature's fights (`TODO(fight-sim-rank-her-drift)` in its
NOT SIMULATED list; none in that run since).

**Corrected 2026-12-01: a creature's attacks started between its ticks.** ACE's monster looks only on its tick
(`Creature.Monster_Tick` sets `NextMonsterTickTime` 0.2 s on, Monster_Tick.cs:10-34, and Landblock.cs:454-462 calls it
no sooner), so an attack whose time has come starts at the next one. `Blows.Sample` started it at the ready time
itself, a tenth of a second sooner at the mean. A Terebrous Hollow Minion (10787) made 52.3 attacks a minute for 6.01
health a second on Qwinnie at 87, and now takes 5.53 a second; four of them killed her in 4.5 % of 2,000 fights with
her heals and now in 0.8 % (`fight-sim matchup 10787 --explain` before, `matchup --pack 10787x4 --healed-fights 2000`
after, on the sheet of the run `00bf4bd23042`). Over 40 sampled kinds the rating's
strikes a second were 6.3 % off the sample at the median and are 1.9 % off (`rate-check`, `check-20261201T024616Z.md`
and `check-20261201T030216Z.md`). The landblock's own tick comes later still and is not counted. A `kills.json` and a
`packs.json` stored before this are of creatures that struck more often, and are made again once.

## What it does not do yet

Each gap is named where it bites, in the output, never papered over.

- **Walking, looting, trips and waits** are not in any rate. `rank` and `matchup` say so beside the number. A ground's
  real rate is the simulated rate less that overhead, which a live log measures. At the Tusker Quarters on 2026-11-15
  the all-in simulated rate is about 336 kills an hour and the log shows about 150: more than half of her hour there
  is not fighting or recovering.
- **Her healing inside a fight is played only in the fights with her heals** ("With her heals", above): the race's
  death chances stay "from full health with no healing", and say so. What those fights do not play is printed under
  every table of them and listed in that section ("What is not played").
- **A swordsman's fights** have no heals, no recovery and no walk, and leave out what "The swing" lists above under "What
  is not played".
- **`rank` ranks by casting time,** not all in: her recovery is in `matchup` only. Its healed columns are verdicts,
  not part of the rate.
- **A creature has to reach her.** The simulator starts every fight with the creature already attacking, which is
  right for a caster and harsh on her for a melee creature she shoots on its way in.
- **Walls are not read for pack sizes.** ACE alerts only neighbours in a visible cell; the census counts every
  neighbour in hearing range, so indoors the pack size is the upper side. A mixed camp is fought as that many of the
  one creature.
- **Events and quests.** A generator that only runs during an event, and a portal a quest flag opens, are not told
  apart from the rest yet (`TODO(fight-sim-events)`): check a ground's way in before building on it.
- **Volleys and rings:** a spell with several projectiles is counted as one projectile striking her
  (`TODO(fight-sim-volley-geometry)`).
- **Wielded treasure** is rolled once for the creature built; another spawn of the same class may hold another weapon.
- **A creature ACE cannot fight offline** is listed under "NOT SIMULATED" with the reason and left out of the ranking.
- **A creature's own heartbeat is not played.** 139 creature weenies state a HeartbeatInterval that is not ACE's 5 s
  (from 1 s to 480 s; one states 0 and has no heartbeat). `creature` and `matchup` print the creature's own interval;
  the kill times, the race and a creature's stamina and mana in its attacks still tick every 5 s, and `matchup` says so
  for such a creature (`TODO(fight-sim-heartbeat)`). Only a swordsman's kill times and race use its own interval for its
  health. The bestiary's table and the client's reader hold the real interval.
- **The opener uses the live decision with initial estimates** ("The opener", above).
  A saved character alone lacks the live fight's evolving timing, mana and incoming damage measurements.
  The target's distance is one figure for every decision, where the live fight reads it anew, and her vitals are full
  at every decision.
- **War shapes of several projectiles are not thrown** ("The finishers", above; `TODO(fight-sim-multi-projectile)`).
  ACE decides which projectiles of a volley or a blast strike by their physics collisions (`SpellProjectile.
  OnCollideObject`, after `CalculateProjectileOrigins` spreads them), and that needs her, the projectiles and the
  creatures in a landblock's physics world; the simulator builds its objects outside any landblock (`World.BuildCreature`),
  so ACE cannot run those strikes offline, and a spread worked out by hand would be the simulator's own model.
- **Cattle are not ranked.** `rank` and its census count `weenie.type` 10 (Creature) alone; a Cow (`weenie.type` 15: the
  Low B belt's cattle) is found by `creature` and `matchup` and is a row of the bestiary's tables, and is no row of the
  ranking yet (`TODO(fight-sim-rank-cattle)`).

## Build

`tools\fight-sim.ps1` builds `tools\fight-sim\Lifestone.FightSim.csproj` into `cache\fight-sim\bin` when its sources,
or those of the client projects it calls (`src\Lifestone.Client`, `Lifestone.Data`, `Lifestone.Net`, their `.cs`,
`.csproj` and `.json`), are newer. The project is outside `Lifestone.slnx` (it needs the ACE build, which a fresh
checkout does not have) and references ACE's assemblies in place. It follows the loot simulator's offline boot (M5 item
7). Since 2026-11-19 it also references `Lifestone.Client` (engine-free: no Godot), so the fights with her heals call
the client's own rules; that brings Lifestone.Data's one package, Chorizite.DatReaderWriter, the repository's own. The
two transitive packages `Directory.Build.props` keeps out of every Lifestone build output are kept out of the tool's the
same way (the props do not reach a project outside `src\` and `tests\`): no package is added.

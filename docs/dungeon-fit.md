# Dungeon fit: which dungeons a character can run

One command takes a character's sheet and answers which dungeons of the world that character can run, and what each
pays an hour. The sheet can be the character as the shard last saved it, or a what-if sheet on top of it: different
attributes, skills, vitals, level, spells, caster or quest flags.

It joins three tools that already exist:
- the dungeon maps ([dungeon-maps.md](dungeon-maps.md)): every dungeon of the world, with its rooms, spawns and best
  fight spots;
- the fight simulator ([fight-sim.md](fight-sim.md)): ACE's own combat code, offline;
- a cache, so nothing is worked out twice.

## Running it

```powershell
pwsh -File tools\dungeon-fit.ps1 -Her Qwinnie
pwsh -File tools\dungeon-fit.ps1 -Her Qwinnie -Set "War Magic=420,Life Magic=400,health=300,level=80"
pwsh -File tools\dungeon-fit.ps1 -Her Qwinnie -Quests "BlackSpearTemple_Flag"
pwsh -File tools\dungeon-fit.ps1 -Her Qwinnie -Wield "Minor Smoldering Atlan Wand" -With "Lightning Bolt VII"
pwsh -File tools\dungeon-fit.ps1 -Her Qwinnie -BoltsOnly
pwsh -File tools\dungeon-fit.ps1 -Her Qwinnie -Nearest -Level 80    # her latest numbers, ranked as if she were 80
```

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
   - the quests that let her through a portal.

   The run's key is the SHA-256 of that file, leaving out her level and her portal quests. Neither changes a fight,
   and the ranking reads both fresh each time (`spots --level`, `--quests`). Three more things go into the key:
   - a hash of the simulator's sources and of the client folders it imports (`Session.Casting`, `Grounds`, `Mage`,
     `Scenarios`, `Vitals`);
   - the ACE build's `ACE.Server.dll`;
   - the world SQL, and the death model (`healed-<fights>` or `bolts-only`).

   ACE reads a killer's level only for the rare-drop rule (Creature_Death.cs:593-601). The experience a kill gives and
   the damage path do not read it, so `-Level N` (or `level=N` in `-Set`) costs only the ranking.
2. **The world's dungeon maps.** The world walk's `maps` verb builds them once per key, which took 3 minutes on
   2026-11-22. The key is made of:
   - the world SQL's SHA-256;
   - each dat's name, size and time;
   - a hash of the maps code: `src/Lifestone.WorldWalk` and `src/Lifestone.Client/Session/Grounds/Maps`, without the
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
   - `fit.md`: the best dungeons she can run, and the best ones shut to her with the reason;
   - `fit.tsv`: every dungeon that pays her, with the same landing figures as four columns (`bolts_land_min`,
     `bolts_land_max`, `magic_defense_min`, `magic_defense_max`);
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
  she can take, past packs she survives (docs/dungeon-maps.md).
- **She survives every pack at the spot.** With her heals (the default), a pack counts as safe when at most 1 fight
  in 100 is not won. "Not won" means she died, ran out of mana with some still alive, or stalled.
  - Those fights are the simulator's fights with her heals (`InFight.cs`). Every cast is chosen by the client's own
    rules: the emergency heal, the drains, the stamina-to-mana dance, and the war pick for the bolt. Mana is counted.
  - The bar is `rank`'s own healed bar.
  - With `-BoltsOnly`, a pack counts as safe at 1 death in 200 fights or fewer, with no heal and no mana count. That
    is the model the maps were checked against live.
- **The spot pays.** Its figure is the experience an hour she makes standing there: what reaches her, killed with her
  fastest bolt, with the recovery between fights. Walking between spots, looting, buffing and town trips are not in
  it.

**Her bolts land.** Each bolt goes through ACE's resist roll: her War Magic against the creature's Magic Defense, its
buffs in (SpellProjectile.cs CalculateDamage → WorldObject_Magic.cs TryResistSpell, MagicDefenseCheck). A resisted
bolt is a cast that did nothing, so the figure above already counts the misses. The report's "Her bolts land" column
shows the share that land on the kinds at the best spot, lowest to highest, with their Magic Defense. It is read from
the kills file's `land` and `magic_defense`; fizzles are a separate roll. For example, on 2026-11-22, with her War
Magic at 386, `fight-sim matchup "Bronze Statue of a Shadow" --her Qwinnie` gave Magic Defense 377, and 56.7% of her
bolts landed. The cell reads "not known" when no kind at the spot has a land figure. Numbers worked out before these
fields existed are never reused, because the simulator's code is part of the run's key.

The check on the figure: at level 70 the ranking gives the Tusker Armory 11.2 M XP an hour. Her live rate there was
10,947,192 XP an hour (run 13's cycle line, `cache/m6/sprint/run13/step3-levelup.log`, 2026-11-22T02:51:13Z).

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

`-Bars`, `-Wield`, `-With` and `-Quests` are the simulator's `--bars`, `--wield`, `--with` and `--quests`.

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

**Growing it** (`BuildGrowth`, in the client beside the spending rules). It makes the same projection the ladder
already makes of the climber (`SpellPlan`'s planned War Magic), for any starting attributes:
- the experience is the XpTable's total for the level;
- the skill credits are what the creation left plus each level's, spent on the climber's order (`SkillCreditPlan`),
  each skill trained once the credits cover it;
- the spend is the climber's planner (`MageSpendingPlanner.Compute`) with her shares, the ladder's caps, the Strength
  floor, the health floor bought on her way to the level from the build's own Endurance, and the buff pushes.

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

## The cache

Everything is under `<repo>/cache/dungeon-fit/` of the main checkout, whichever worktree runs the command. It is
gitignored: the maps are dat-derived and never committed.

| Path | What it holds |
|---|---|
| `maps/<key>/` | the world's dungeon maps (about 600 MB); `maps/<key>.complete.json` beside it once built |
| `runs/<name>/<key>/` | one sheet's fight numbers: `sheet.json` (the sheet they are for), `run.json` (the simulator code, model and time, which `-Nearest` matches by), `kills.json`, `packs.json`, the logs |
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
rebuff alone does not change it, because the sheet leaves out an enchantment's layer, caster and time. A level or a
portal quest alone does not change it either.

## Open

- **`TODO(dungeon-fit-pack-rounds)`:** after 10 rounds the ranking may still ask about packs that have no verdict.
  It then judges them by its share rule, and the run says how many: 13 for Qwinnie at level 80 on 2026-11-22.
- **Generator rows with no cell.** Some dungeons' generator rows name no cell (`TODO(ground-draft-scatter)`), so
  their slots stand at the generator. For example, the Black Spear Temple's 126 ruschk slots stand at 42 generators.
  Those dungeons' spots are not trustworthy until the scatter is modelled.
- **A change outside the key's folders that alters a number is not seen.** Pass `-Refresh` after one.
- **A verdict near the bar is a 200-fight sample.** Every sample is seeded and drawn over 20 spawns
  ([fight-sim.md](fight-sim.md), "The samples"), so a rerun of the same sheet gives the same verdicts. Two builds meet
  the same spawns. A pack close to 1 in 100 is still judged on 200 fights; `fight-sim packs --healed-fights 2000` on its
  mix says where it really sits.
- **`TODO(maps-burst-mixes)`:** a pack with more than 64 mixes is judged only by the mixes no swap makes harder, which
  is an assumption. Past 64 of those, the shot is left out as not safe. The spots log counts both.
- **Quest steps are not modelled.** A quest-gated dungeon is listed as shut, with the quest named. `-Quests` shows what
  it would pay; what the quest takes is a separate question.

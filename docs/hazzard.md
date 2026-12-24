# Hazzard, the swordsman

Hazzard is the second kind of climber: an Aluvian man with a sword and a shield, who plays by himself from level 1 as
Qwinnie the war mage does. This page holds his design: what differs from a war mage, what his credits buy, how a swing
works on the server, where he climbs, and how he is started and stopped. How any climber plays is
[session.md](session.md) (its map by topic) and the standing rules are [autopilot-rules.md](autopilot-rules.md).

Sources below: "SELECT" is a read-only query of the world database (`ace_world`); ACE files are under
`ACE.Server/` at 95ef426d.

## One engine, and the role is data

One engine plays every climber. What differs between two kinds is `CharacterRole`
(`src/Lifestone.Client/Session/Mage/CharacterRole.cs`), a record the character carries: `plays_as` in the settings file
picks it, `CharacterPolicy.Role` holds it, and the session's state hands it to every rule (`state.Policy.Role`).

| What | War mage (`plays_as = climber`) | Swordsman (`plays_as = fighter`) |
|---|---|---|
| Ladder | `war-mage.json` | `fighter.json` |
| Attack | war bolts, a caster in hand | swings, a weapon and a shield in hand |
| Attributes at creation | Coordination, Focus and Self 100, the rest 10 (`endurance_for_coordination` swaps two) | Strength, Coordination and Focus 100, the rest 10 |
| Specialised at creation | War Magic, and Life Magic when the credits cover it | Melee Defense and Heavy Weapons |
| Then, in order | Life, Item, Mana Conversion, Creature (with the buff bot) | Shield, Healing, Item, Life, Creature |
| Experience | 55% to the four magic skills, 20% to Focus and Self, 5% each to Mana Conversion, Max Mana, Endurance, Max Health and Max Stamina | twelve shares, his weapon skills first ("How he spends experience") |
| Starter foci | War, Life | Item |
| Buffs of his or her own | the climber's lines | the same, without the wand's and Mana Conversion's, and Heavy Weapon Mastery for War Magic Mastery |
| Kept aside in the pack | war casters and a caster's great cantrips | no caster, and a fighter's great cantrips |
| Asked of the buff bot | `all` | `sword` (`buff_bot_word` in the settings file, and `--autopilot-buff-bot-word` over it, name another round) |

Three rules follow climbing a ladder, not being a mage: cheat-free, the buff bot's bank and the level up job itself
(`CharacterPolicy.PlaysLadder`).

**A rule asks the role, never the name and never the mage's own ladder.** `EngineRatchetTests` counts the reads of
`LadderLoader.WarMage` and `BuffProfiles.Climber` that are left (`WarMageNamed`,
[automation-engine.md](automation-engine.md) section 4), and `ClimberRecordDatTests` holds what the war mage's creation,
credits, spending and buffs come to, so a change made for the swordsman cannot move her.

## What his credits buy

The heritage gives 52 credits (`HeritageGroupCG`, the dats) and the levels the rest (`XpTable`'s skill credit list). Costs
are the SkillTable's. `CharacterRoleTests` works the table out from the dats.

| Level | Skill | Cost | Spent of earned |
|---|---|---|---|
| Creation | Melee Defense specialised | 20 | |
| | Heavy Weapons specialised | 12 | |
| | Shield, Healing, Item Enchantment trained | 2, 6, 8 | 48 of 52 |
| 9 | Life Magic trained | 12 | 60 of 60 |
| 26 | Creature Enchantment trained | 8 | 68 of 68 |

- **Shield and Healing come first** because their gear is given once, with the creation: the starter pack of each trained
  skill is `starterGear.json`'s (ACE `PlayerFactory.cs` 225-300). Shield gives the Round Shield (93), Healing the Handy
  Healing Kit (628), Item Enchantment the Training Wand (12748) and the Foci of Artifice (15269), and Heavy Weapons, for
  an Aluvian, the Training Dirk (12739).
- **Item Enchantment** casts the armour and shield lines the buff bot leaves to the character.
- **The level up job trains the last two** in this order (`SkillCreditPlan`). What the credits hold after level 26 banks:
  Alchemy is trained only when a job needs it, as a mage's is.
- **A creation that buys anything else is refused** before the old character is deleted (`CharacterRole.CreationRefusal`,
  asked by `ClimberCreateScenario`): a character is re-made only by deleting it.

## How he spends experience

The spend is every climber's ([session.md](session.md) section 67): the floors first, then the shares, then what the
shares leave. What is his own is data on the role: `SpendSplit.Swordsman`
(`src/Lifestone.Client/Session/Mage/SpendSplit.cs`) and `stat_cap` in `fighter.json`. `SwordsmanSpendTests` runs it at
every level from 2 to 126 on the dats' tables and prints his sheet.

**His shares,** in percent of what the floors leave:

| Share | Percent | Share | Percent |
|---|---|---|---|
| Heavy Weapons | 24 | Endurance | 7 |
| Melee Defense | 17 | Item Enchantment | 3 |
| Strength | 16 | Life Magic | 3 |
| Coordination | 10 | Healing | 2 |
| Quickness | 8 | Creature Enchantment | 1.5 |
| Max Health | 8 | Shield | 0.5 |

- **They are a model's figures,** until the simulator prices his swing. The log warns of them once a session
  (`TODO(fighter-spend-figures)`).
- **What a share cannot spend goes to Heavy Weapons and Melee Defense,** the cheaper next rank first: the share of a
  skill not trained yet, of a stat at its limit or its end, and the rest that does not pay a next rank.
- **No attribute and not Max Health costs over 10% of the experience earned.** `aim_percent` is 10 for him and 5 for the
  mage: it limits Max Health and Endurance, and it is what the health floor may spend on each of them.
- **The floors are hers too:** Strength for the load he carries, base health for the ground, 2.5% of the experience
  earned for each attribute and 0.5% for each trained skill. No share names Focus and Self, so that floor alone raises
  them.
- **The creation's free ranks count.** A skill trained at creation has 5 ranks that ACE books as 526 experience spent
  (`Player_Skills.cs` 182-186). His shares split the experience earned and those ranks together, so none of what he
  earned is kept back for them.

**His own buffs come before the shares,** right after the floors for the load and for health. A buff level is used when
it lands three times in four (`plan_buff_chance`), and ACE's chance is 0.75 at 16 points of skill over the spell's power
(`SkillCheck.GetMagicSkillChance`). So the ranks that bring the next level there, up to IV, are bought first:

- **One line speaks for its school,** since every line of a school has the same power at the same level: Impenetrability
  for Item Enchantment, Armor Self for Life Magic, Heavy Weapon Mastery Self for Creature Enchantment.
- **A line the buff bot casts on him asks for nothing.** No round of the bot casts on armour or a shield, so Item
  Enchantment always asks. The `sword` round casts the other two lines; `all` and `tusker` cast Armor Self only. One
  failed stop at the bot does not change that: a rank is never taken back, so the round counts until a whole buff cycle
  (45 minutes) has passed without it (`BuffBotCover.CountedOn`).
- **What stands on him counts:** the bot's Focus, Willpower and masteries where its round casts them, his own where it
  does not and he knows them, and the 5 points an Aluvian has on every skill (`PlayerFactory.cs` 543-548).
- **His mana must hold the cast.** No rank is bought for a level that costs more than his whole mana. Impenetrability is
  the dear one: the server charges it by the clothing, armour and shield he wears (`Creature.CalculateManaUsage`,
  `Creature_Magic.cs`), 20 and 4 a piece at II, 30 and 6 at III, 40 and 8 at IV (the spell table). With eight pieces on,
  IV costs 104. No share of his names Self or Max Mana, so his whole mana is small: 51 at level 5 with the `sword` round's
  Willpower up, 72 at 18, 106 at 31 and 194 at 126.
- **The price is limited:** a school's ranks may have cost 30% of the experience earned for level II and 10% for each
  level after it. These two are figures to replace, as the shares are.

The level at which he has the ranks (`SwordsmanSpendTests`):

| The bot's round | II | III | IV |
|---|---|---|---|
| `sword` | Item at 5 | Item at 18 | Item at 32, or at 26 with his own Item Enchantment Mastery up |
| `all`, `tusker` | from creation | Item at 13 | Item at 22, Creature at 26 |
| none | none asked | Life at 22, Creature at 26 | Creature at 37 and Life at 38, or at 27 and 40 with his own Creature lines up |

With no round of the bot his whole mana is his bare Self, 14 at level 9 and 27 at 17. That holds neither Impenetrability
II (40) nor Armor Self II (30), and by 17 his shares have brought both skills there. The log names each level that waits
for mana (`xp: push: ... waits`).

**The scrolls follow the ranks.** The learn plan ([session.md](session.md) section 68) buys the lines of his own profile,
each level when he lands it three times in four on the skill the round leaves him. Under the `sword` round that is
Impenetrability II at 5, III at 18 and IV at 31, and his own school masteries from 26. Heavy Weapon Mastery Self stands
in the scrivener catalog as a line only his role learns (`role_lines`).

**What waits for a figure.**

- **His sword's own requirement.** A Minor Atlan Sword asks for 325 raw Heavy Weapons (SELECT `weenie_properties_int`
  types 158 to 160 of 46091). The shares bring it at level 61, whatever the bot casts. No rule buys toward it, as one does
  for a mage's wand (`TODO(fighter-wield-spend)`).
- **Arcane Lore and Run past the 0.5%.** A mage's rules weigh their ranks against the same experience in her magic. A
  sword skill has no such worth yet, so for him both rules buy nothing and say so once a session
  (`TODO(fighter-spend-worth)`).
- **All eight armour lines in one pass.** From level 32 on, his pass at home ends at its 900 seconds
  (`buff_pass_wait_seconds`) with three or four of the elemental banes uncast: each line at IV asks for 104 mana or more,
  and his whole mana is 108 there (`SwordsmanBuffPassTests` has the pass at 40). Impenetrability and Bludgeon Bane come
  first in the pass.

The same data grows a build of his offline (`BuildGrowth.Grow` given his role, [dungeon-fit.md](dungeon-fit.md)) and
names the skills whose great cantrips are worth keeping for him (`CantripPlan.Of`).

## How he fights

What the server does with a swing, which every choice below follows:

- **The power bar picks the kind.** A weapon that slashes and thrusts thrusts under 0.33 of the bar and slashes from there
  up (`WorldObject_Weapon.cs`, `ThrustThreshold` and `GetAttackType`). A weapon whose damage is slashing and piercing
  deals the kind of the swing (`Player_Combat.cs` `GetDamageType`).
- **The power bar scales the damage:** the bar plus 0.5 (`Player_Combat.cs` `GetPowerMod`).
- **A creature's resistance scales it again** (SELECT `weenie_properties_float` types 64 and 65):

| Creatures | Slash | Thrust |
|---|---|---|
| Tuskers of the Lodge, Cave, Abode, Quarters and Barracks (11, 235, 1627, 1628, 1629, 22519, 22520) | 0.5 | 1.0 |
| Armored Tusker (11540) | 0.42 | 1.0 |
| Drudges of the Holtburg Redoubt (7, 192, 193, 940, 1468) | 0.86 | 0.75 |

So a weapon that deals both kinds thrusts at a tusker and slashes a drudge. The Atlan sword deals fire either way, so it
slashes both: the fuller bar does more.

**How a swing is chosen** (`Session/Fighter/SwingChoice.cs`). Nine swings are worked out for the creature: high, middle
and low, each at 0.32, 0.65 and 1.00 of the bar. Those are the tops of ACE's three stamina ranges (`Player_Melee.cs`
`GetPowerRange`), and inside a range a fuller bar always does more a second. Each has:

- its chance to land and what it takes when it does, through the armour of the parts that height reaches and the
  creature's resistance (`SwingMath.Blow`, after `DamageEvent.cs`);
- its seconds: the animation out of the dats at his speed, then the bar's refill (`SwingMath.Clock`);
- its stamina: by the power's range and the burden in his hands (`SwingMath.Stamina`).

He takes the swing with the most damage a second. A swing that costs less stamina is taken in its place while the best
does under 12 percent more (`SwingChoice.Margin`). Over his four sheets below and twelve creatures (ten of his ladder, the
Silver Tusker and the Olthoi Swarm Worker) that is 40 of 96 choices, each for 1 stamina and not 2. They give up 7.3
percent of the damage a second on average, 9.9 at most. By the simulator's rows of the 36 where he does at least 1 health a
second, a kill takes 0.4 seconds longer and 2.8 stamina in place of 4.7. The full bar would drain him by 0.21 to 0.67
stamina a second, net of what comes back in a fight; the cheaper swing takes 0.28 at most, and at some sheets he gains.

The answer is the swing, the runner-up, his mean kill in swings, seconds and stamina, what the swing takes of his stamina a
second (`SwingAnswer.Drain`), and one plain sentence of why. The kill starts with the stamina he has. Out of it, ACE reads
his bar as empty when a swing starts and when it strikes, and the bar does not refill: he does a weak thrust, and a
heartbeat pays for a better swing or two (`SwingMath.Kill`). At no stamina the choice is made between those weak swings.
What attacks on him cost him, 1 stamina each, is not in the figures.

**What it reads.** The creature is the bestiary's ([fight-sim.md](fight-sim.md), "The bestiary"). His side is the live
state's and nothing else's (`SwingSheetLive`): his skill, his attributes, what is on him and what is in his hands. ACE
shows a weapon in his hand with the auras he had at that moment folded in, so those are taken out and the ones he has
now put in. What is not known is a named `TODO` in the log and in the answer, never a figure:

- a weapon he has never appraised gives no swing; one appraised in his pack is known, for ACE shows it there without his
  auras;
- a weapon's time that his speed aura hid at the only appraisal is taken at the most it may be, and one shown as 0 with no
  aura on him as the 40 of a weapon that states none. `SwingAnswer.Reading` says whether another appraisal would tell;
- a creature the bestiary does not hold is swung at as bare skin;
- one whose build may hold armour, a shield or an item for its Melee Defense gets a swing and no kill figure, and what the
  swing does a second is the most it may be (`SwingAnswer.IsCeiling`). At level 60 with the round it says 157.6 for a
  Revenant (619), and the simulator, which counts its shield, 84.3.

**One example.** Him at level 35 with the Sword of Lost Light, the Superior Shield and the buff bot's round, before a
Tusker Guard (1629):

| Swing | Lands | Takes on average | Seconds | Health a second | Stamina |
|---|---|---|---|---|---|
| light thrust, low | 77.9% | 68.2 | 1.167 | 45.5 | 1 |
| light thrust, middle | 77.9% | 48.7 | 1.200 | 31.6 | 1 |
| full slash, low | 77.9% | 73.7 | 1.933 | 29.7 | 2 |

The sword does 44 at most with the round's aura. Times 2.87 for a Strength of 225, 0.82 for the bar and 1.05 for a
weapon he has mastered, that is 108.7 before armour. The low parts wear 50 and 60, which pierce meets at 0.8 of that, so
0.591 of it comes through: 48.2 on average, and 128.2 for the critical this sword makes one time in four. The full slash
starts at 198.9, but the guard resists half of it and the swing takes two thirds longer. So he thrusts low and lightly:
a kill in 8.4 swings, 8.9 seconds and 8.4 stamina.

The simulator prints 77.9%, 45.73 a second, 8.3 swings and 8.8 seconds for the same thrust. `SwingSimulatorTests` holds
such rows for four sheets (levels 6, 12, 35 and 60, with the round and without it), each with the command that made it, and
kills in which his stamina runs out.

## Where he climbs

His ladder is `src/Lifestone.Client/Session/Grounds/ladder/fighter.json`. A band starts no lower than every portal on the
way admits him, the entry's included; `LadderTests` walks each level of each band through the travel file. The levels are
the portals' `MinLevel` (SELECT `weenie_properties_int` type 86).

| Levels | Ground | What sets the first level |
|---|---|---|
| 1 to 4 | the Training Academy and the Pathwarden chest | character creation |
| 5 to 9 | the Holtburg Redoubt | the Academy ends at 5. The entry 4935, on foot from Holtburg, admits 1 to 20 |
| 10 to 11 | Tusker Lodge | the Town Network's portal to Oolutanga's Refuge (43002) admits from 10; the entry 22688 from 5 |
| 12 to 19 | Tusker Cave | the entry 22665 admits from 12 |
| 20 to 29 | Tusker Abode | the entry 22654 admits from 20 |
| 30 to 34 | Tusker Habitat | the entry 22678 admits from 25 |
| 35 to 39 | Tusker Quarters | the entry 22692 admits from 30 |
| 40 to 59 | Tusker Barracks | the entry 22661 admits from 40 |
| 60 on | Tusker Armory | the entry 22657 admits from 50 |

The move-on figures in the file are the war mage's for the same grounds, marked `TODO(fighter-ladder-figures)` until the
simulator prices his swing there.

## Starting him

He is the one character of the account `hazzard`. An automated run on that account enters and makes only him, and a run
on any other account can do neither (`AutomatedAccountRule`). The account is added once, with the setup script of the
checkout that runs the backend ([development.md](development.md), "Adding an account"). The backend is up before any
start: `tools\climb.ps1` refuses without it and never starts it.

```powershell
pwsh -File tools\climb.ps1 -Climber Hazzard -OneWindow             # make him, play his first journey, then the level up job
pwsh -File tools\climb.ps1 -Climber Hazzard -SkipCreate            # go on with the level up job
pwsh -File tools\climb.ps1 -Climber Hazzard -OneWindow -Resume     # finish a first journey that was cut short, then the level up job
pwsh -File tools\climb.ps1 -Climber Hazzard -OneWindow -Recreate   # delete him and make him again
```

`-PlanOnly` on any of them prints what it would run and starts nothing. `-TargetLevel` names the level the run ends at;
without it his settings file decides, and that names none.

- **His window** stands off the desktop at 800x600, so he can play beside another game.
- **His settings file** is `Autopilot-Hazzard.ini` in the climb's own user data. The first start copies it from
  `tools/templates/Autopilot-Hazzard.ini`. Later starts keep the file he has; `-Recreate` renames a changed one aside and
  copies the template again, once the script has nothing left to refuse. The whole run is played by it, his first journey
  included (`JourneyPlan.FirstJourneyUnderPolicy`).
- **His desk** is `cache/avatar/hazzard`, and it takes orders: `pwsh -File tools\order.ps1 -Run hazzard <order>`
  ([commands.md](commands.md)), given in the checkout he was started from. The ground rating prices war bolts and no
  swing (`KindRating`), so an order (`hunt`) sends him to a hunting ground. No quest starts without an order either: a
  quest's fight does not swing yet, and each run's log says so once (`TODO(swing-quest-fights)`).

### What a start refuses

A climber's row says which word its settings file must say (`JourneyPlan.PlaysAs`) and whether a start keeps the living
character (`JourneyPlan.KeepsLiving`). His is kept, and Winnie's and Qwinnie's are not. `ClimberStartRule` holds the
refusals of the game and of the headless host.

| Start | Refused when |
|---|---|
| any | a run of his that `climb.ps1` started has not ended ("One run at a time", below) |
| any | the settings file he would play by, his own or the one `-Settings` names, does not say `plays_as = fighter`: any other makes and plays a mage |
| the first one | he lives. The text names the three ways on |
| the first one or `-Recreate` | the account has no free character slot. He is not deleted then, since nobody could be made |
| `-Resume` | nobody lives, he stands in a state it cannot go on from (below), or `-OneWindow` is not given |
| two of `-SkipCreate`, `-Resume` and `-Recreate` | always |
| `-Resume` or `-Recreate` for Winnie or Qwinnie | always: every start makes them again |

The settings file is read before anything signs in: by `climb.ps1`, by the window
(`ClimberStartRunner.RefusalBeforeSignIn`) and by the headless host. The level up job asks the same of the file it plays
by (`AutopilotHostLogic.PolicyRefusal`). Whether he lives is read from the character list, so that refusal comes after
the login and before anybody is selected, deleted, made or entered.

### One run at a time

The server keeps one session an account (`account_login_boots_in_use`, `AuthenticationHandler.AccountSelectCallback`). A
second sign-in ends the session that is there and is itself sent away. So a start beside his live run would throw that
run off, even a start the game then refuses because he lives.

`climb.ps1` holds a lock for the account from before its first process to its own end: `climbers/hazzard.lock` in the
backend's runtime folder, which every checkout shares. A second start is refused by name before anything signs in, and
the text says where the first one logs, its process and the file that ends it. The system frees the lock with the
process. Winnie's and Qwinnie's starts hold theirs the same way.

Two things hold no lock, and a start beside them throws them off: a game that outlives a killed launcher, and a session
started with `tools\play.ps1`.

### Finishing a first journey

`-Resume` enters him where he stands. It waits for every object his lists name, and checks his attributes, his skills and
that he has spent no experience. Then each part of the first journey says from the state alone what is left of it
(`JourneyResume`). A part that is done is passed over, with a line that says so.

| He stands | What is played |
|---|---|
| in the Academy | what is left of its skip, then the Pathwarden chest |
| in Holtburg with the Pathwarden token | the chest from its start |
| in Holtburg with the chest's key | the chest from its unlock |
| in Holtburg with the trinket and no key | what he took is worn and the quest is closed. A piece still in the chest is lost, and a warning names it |

Any other state is refused by name, and he stays as he is:

- he stands in another place, or in another copy of the Academy past its first room;
- he is in Holtburg with neither token, key nor trinket;
- he gave the Academy's Exit Token back and the way out never came: Jonathan gives it once;
- he has spent experience or trained a skill, so the level up job has had him: `-SkipCreate` goes on;
- an object his lists name does not arrive, or the lists cannot be read.

### Stopping him

```powershell
New-Item cache\avatar\hazzard\stop
```

The level up job looks for the file every 5 s (`StopFileWatch.PollSeconds`). He recalls home, then the game logs off and
quits. Delete the file before the next start, which is refused while it is there.

Nothing reads the file before the level up job begins: written earlier, it ends the run there. A run that ends during the
first journey is gone on with by `-Resume`.

### What a re-creation leaves behind

The old copy stays on the account, pending deletion. The server mod purges the old copies of the names it lists, and his
is not one: it answers `own-character`, and the start goes on with a warning. The server drops the copy by itself:

- `CharacterHandler.CharacterDelete` stamps it with now plus `char_delete_time`, 3600 s;
- `Session.CheckCharactersForDeletion` removes it at the account's first login or log off after that time;
- until then it holds one of the account's 11 character slots (`max_chars_per_account`), since `GameMessageCharacterList`
  lists it. His name is free at once (`ShardDatabase.IsCharacterNameAvailable`). Of the two on the list, the living one is
  entered, clicked and gone on with (`CharacterListState.Named`).

Both figures are SELECTs of `ace_shard.config_properties_long`.

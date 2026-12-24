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
- **A creation that buys anything else is refused** before the old character is deleted (`CharacterRole.CreationRefusal`,
  asked by `ClimberCreateScenario`): a character is re-made only by deleting it.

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

So a tusker is thrust at and a drudge is slashed.

### A run of swings

The server repeats a swing by itself until the target is dead or out of its reach, or he is busy. So a fight asks once
and then follows the server's messages. One class does that for every fight: `SwingRun` (`Session/Fighter`). It is built
round one rule of ACE's `Player_Melee.cs`: **while the server holds a living target, another attack is swallowed without
an answer.** `SwingHold` keeps what the server holds, one for the session, also when a run is dropped in the middle. While
`ServerHolds` is true nothing else may attack, begin a walk or change what is in his hands. Each attack belongs to the run
that asked for it: a run left behind counts and stops nothing of the next one's.

- **From where.** Within 0.6 m of the target's body, or within 4.0 m in a line his own body can pass, the server turns him
  and swings. Walls, a hill, a step too high for him and every other creature stop his body; players and pets do not. From
  anywhere else the server runs him straight at the target, and that run knows no walls and no forbidden cells. So a run
  asks only from inside the reach (`SwingReach.Read`). The way there is a walk of our own, to the place
  `SwingReach.StandFor` names: 3 m from the target, on ground he can stand on, in a clear line. At a ledge the client is
  stricter than the server: a drop of more than 0.6 m is in the way too, though his body steps down some of them.
- **A charge that gets stuck** met something the client does not see. The run ends out of reach. No line past that place
  is read as clear or named again until the target has moved a metre.
- **The end** is the message 0x01A7 with a code other than 0, and nothing else.
- **Asked again,** when it ended with the target alive and he may still swing: at once after a swing; after a second when
  the server was busy, four times at most; after a charge the server cut short, while each gains 3 m. Two attacks in a row
  without a swing end the run.
- **A stop** is one cancel. The server lets go at once, or after the swing under way. With no answer for 5 s the run is
  stalled, and the log warns. A stop asked for before the server's first sign waits behind the attack for that sign: a
  full refill at most (1 s). Behind a silent server it waits out the attack's own 20 s before the 5 s begin.
- **A second end message** follows a cancel that comes in the refill or in the turn: the server's next step finds no
  target and ends the attack once more. The next run waits for it, no longer than the refill or half a turn (1.4 s) and
  0.25 s for the link. One that comes later still is not counted against the new target. When the server shows no sign of
  the new attack for 1.25 s after that message, a full refill and the link, the message was the new attack's own end, and
  the run asks again.
- **When he dies or leaves the world** the run ends and asks no more.
- **A kit or a drink** keeps him busy, and the next swing ends the run by itself. No cancel goes first.
- **The blow that kills** sends no hit message. The kill notice and the dead target are the proof, and the fight's tally
  counts such kills apart (`FightTally.SwingKills`).
- **The height and the power** stay for the whole run. A second request would change them, but one that crosses the end
  message on the wire begins a run nobody knows of.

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

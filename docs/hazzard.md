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
| Wands held | two, one of them in the hand | one, in the pack |
| First armour | the starting chest's robe | the starting chest's plate ("His first armour") |
| Casts in the field | yes | not yet (`TODO(fighter-own-buffs)`, "What his hands hold") |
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

**The level up job has no swing yet** (`TODO(swing-fight)`). Its fight enters the magic mode and casts war spells
(`FightScenario`, the stage `mode-magic`), so on the ground it would fail by name and leave him there. The job therefore
asks the fight station before the way out (`IStationFactory.Refuses`), and the run ends in town as `failed:fight:no-swing`.
The stops before it are made: the bind, the buff bot's round and a town trip that is due.

## What his hands hold

One rule says what a climber's hands hold while nothing is cast (`RoleHands`), and one routine puts it there and checks it
(`HandsRun`). For a war mage it is her caster. For him it is the best one-handed weapon of his weapon skill that he may
wield, and the best shield. The start audit, a recovery, a death, the worn restore and a town trip all run it.

- **The hands are emptied first, in peace.** The server refuses a caster beside a weapon or a shield, and takes no piece
  off by itself (`Player_Inventory.cs` `CheckWeaponCollision`).
- **The weapon** is the one with the highest mean hit times swing speed (`WeaponJudge`). A hit is drawn evenly between the
  least and the most (`DamageEvent.cs`). The speed is 1 / (1 - Quickness / 300 + weapon time / 150), held between 0.5 and
  2 (`Creature.GetAnimSpeed`). The auras on him count. The creature, the strikes in a swing and the item's own spells do
  not.
- **The shield** is the one with the highest armour level, then the lighter one.
- **A piece that is not read is not judged.** The log names it (`TODO(hands-unread-item)`). A piece the server refuses is
  passed over by name and the next best goes on. A pinned piece in the hand stays there.
- **After a death** the same two go back. Under level 35 a death takes nothing from the hands, and a bonded weapon stays at
  any level (`Player.CalculateDeathItems`). When no weapon is left he fetches the corpse with bare hands, and they are
  filled from what it gives back.

**The Academy's two oils are used at the end of his first journey** (`OilCraft`), on the dirk and then on the wand. The
crafts are recipes 2465 and 2470 (SELECT `recipe` with `cook_book`, source 12711): no skill, no difficulty, and the oil and
the weapon are used up. The server refuses a craft while he is busy (`RecipeManager.cs` 45), and the last piece he lifts from
the chest keeps him busy for 0.73 s. So the use waits for that, and a busy answer gets one more. A craft that fails is named,
and he goes on with the dirk he has. A mage's oil is used on her first town trip.

| Weapon | A hit | Weapon time | Swing speed at Quickness 10 | Mean hit times speed |
|---|---|---|---|---|
| Training Dirk (12739) | 5 to 10 | 25 | 0.88 | 6.6 |
| Academy Dirk (12750) | 9 to 18 | 15 | 0.94 | 12.7 |

The hits and times are SELECTs of `weenie_properties_int` types 44 and 49 and `weenie_properties_float` type 22. The
Academy Dirk also adds 3% to his attack and his defense (types 62 and 29) and is bonded.

**One wand stays in the pack** (`CharacterRole.CastersWanted`), for the buffs he is to cast himself. He does not cast them
yet: the magic mode asks for a caster in the hand, and no rule puts the dirk and the shield away for one
(`TODO(fighter-own-buffs)`). `CharacterRole.CastsInTheField` is the one switch. While it is off:

- his own buff pass is passed over, the log says so once a visit, and the buff bot's lines stand alone;
- no trip is made for tapers, scarabs, mana potions or a scroll. A visit made for another reason still buys the scrolls.
  The Platinum Scarab the bot asks for from level 60 is stocked as a mage's is.

Three more things ask for a caster in the hand and fail by name for him: a quest's own fights, lighting a piece of gear,
and a recall he has learned.

## His first armour

The starting chest in Holtburg gives plate or a robe. A mage takes the robe. His role names the plate
(`CharacterRole.ArmourBlock`, the block `armour_plate_off` of `quests/pathwarden.json`):

| Piece | Armour level | Burden | Its own spells beside Impenetrability II |
|---|---|---|---|
| Plate Hauberk (33597) | 120 | 2,500 | Strength II |
| Plate Leggings (33601) | 120 | 2,000 | Endurance II |
| Helm (33607) | 120 | 600 | Focus II, Willpower II |
| Gauntlets (33606) | 120 | 900 | Coordination II |
| Sollerets (33605) | 120 | 540 | Quickness II |

The robe (40439) has armour level 50 and burden 200. The figures are SELECTs of `weenie_properties_int` types 28 and 5 and
of `weenie_properties_spell_book`. Every piece is bonded and asks for no skill or level.

**The buff bot's round comes before the chest** (`PathwardenStation`), as it does for any set of armour. Then the coat and
the boots he was made with are dropped, and the pieces are lifted and put on in the table's order. `JourneyResumeTests`
holds what he carries at each step, with his whole starter pack on him:

| After | Burden |
|---|---|
| the coat and the boots are dropped | 1,632 |
| the hauberk | 4,132 |
| the leggings | 6,132 |
| the helm | 6,732 |
| the gauntlets | 7,632 |
| the sollerets | 8,172 |
| the trinket (41513) | 8,232 |
| the Great Mana Charge (4616) | 8,282 |

His capacity is 150 a point of Strength (`Player.GetEncumbranceCapacity`), and a load under it does not slow him
(`EncumbranceSystem.GetBurdenMod`). In the plate he is at 39% of it with the bot's Strength line on him (21,000) and at 48%
with the hauberk's own alone (17,250). Other clothes from his creation, or a gem a quest gave him before the chest, add
their own burden.

**The plate stays on** (`CharacterRole.KeepsFirstArmour`). Every rule that would take a worn piece off asks one question
first, whether it is pinned (`Wardrobe.IsPinned`), and the answer for these five is yes. Those rules weigh armour, burden
and spells for a mage: a town trip's own wear, the outfit swap, the armour found on a hunt, a quest's wear plan and a
sale. So he wears no better piece in their place until a judge of his own stands there (`TODO(fighter-armour-judge)`). The
leather set a mage's town trip can buy is not for him (`CharacterRole.BuysLeatherSet`).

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
- **Beside another climber** he takes his turn at the buff bot, which serves one character at a time:
  `-GameOption '--autopilot-buff-bot-turn-file=cache/<file>'`. A visit then asks the bot for nothing until that file has been
  written within the last minute, by whoever watches the other climber finish a round. Each ask looks at the file anew: the
  credit word, the fee, the round's word, and that word told again after a line that did not land, no answer or a walk back.
  A wait lasts up to 75 minutes and then ends the visit by name (`no-turn`). After a death whose corpse holds an item, or
  coin enough for a trip, it ends 30 minutes before the corpse rots (`DeathHandler.FetchBy`), and the corpse is fetched
  without the round. It counts in no limit of a station or of the first journey (`BuffBotTurn`). A run with `-Minutes`
  counts it, and its hard stop allows the first journey 2,400 s: give it `-HeadlessTimeoutSeconds 6900`. Only the game's
  window waits, so the script takes the option with `-OneWindow` or `-SkipCreate` and refuses it for a start whose first
  journey plays without one. A way out that asks the bot for a portal (`koji_portals`, off in his settings) does not wait.
- **His settings file** is `Autopilot-Hazzard.ini` in the climb's own user data. The first start copies it from
  `tools/templates/Autopilot-Hazzard.ini`. Later starts keep the file he has; `-Recreate` renames a changed one aside and
  copies the template again, once the script has nothing left to refuse. The whole run is played by it, his first journey
  included (`JourneyPlan.FirstJourneyUnderPolicy`).
- **His desk** is `cache/avatar/hazzard`, and it takes orders: `pwsh -File tools\order.ps1 -Run hazzard <order>`
  ([commands.md](commands.md)), given in the checkout he was started from. The ground rating prices war bolts and no
  swing (`KindRating`), so only an order (`hunt`) names him a hunting ground, and until the job has a swing that order ends
  the run in town ("How he fights"). No quest starts without an order either: a quest's fight does not swing yet, and each
  run's log says so once (`TODO(swing-quest-fights)`).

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

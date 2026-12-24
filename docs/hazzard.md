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
| Experience | 55% to the four magic skills, 20% to Focus and Self, 5% each to Mana Conversion, Max Mana, Endurance, Max Health and Max Stamina | thirteen shares, his weapon skills first ("How he spends experience") |
| Starter foci | War, Life | Item |
| Buffs of his or her own | the climber's lines | the same, without the wand's and Mana Conversion's, and Heavy Weapon Mastery for War Magic Mastery |
| Kept aside in the pack | war casters and a caster's great cantrips | no caster, and a fighter's great cantrips |
| Wands held | two, one of them in the hand | one, in the pack |
| First armour | the starting chest's robe | the starting chest's plate ("His first armour") |
| Casts in the field | yes | no: his own buffs alone, with sword and shield put away ("His own buffs") |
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
| Heavy Weapons | 24 | Max Stamina | 3 |
| Melee Defense | 15 | Item Enchantment | 3 |
| Strength | 16 | Life Magic | 3 |
| Coordination | 10 | Healing | 2 |
| Quickness | 8 | Creature Enchantment | 1.5 |
| Max Health | 7 | Shield | 0.5 |
| Endurance | 7 | | |

- **Most of them are a model's figures.** The log warns of them once a session (`TODO(fighter-spend-figures)`). Two
  questions are settled by the simulator (`fight-sim matchup` on a build of his, `--build-buffs bot`, no heals):
  - **Max Stamina pays.** At 0 stamina his Melee Defense counts as 0 (`Creature_Combat.cs` `GetEffectiveDefenseSkill`).
    At level 20, with five Tusker Redeemers (22520) on him, 3% of his experience moved there from Melee Defense and Max
    Health takes the fights in which he runs out from 64.0% to 0.6% and his deaths from 9.3% to 0.7%. With six it takes
    his deaths from 92.0% to 40.3%. His experience a second while he swings stays the same.
  - **More Strength than the limit below allows does not.** At level 20, 10% of his experience moved from Heavy Weapons to
    Strength is 12 more Strength and 8 less attack skill: 4.6% more experience from Tusker Crimsonbacks (1627), which he
    hits 99.9% of the time, and 0.4% more from Redeemers.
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
  IV costs 104. The shield lies in the pack while he casts, so the rule does not count it. No share of his names Self or
  Max Mana, so his whole mana is small: 51 at level 5 with the `sword` round's Willpower up, 72 at 18, 106 at 31 and 194
  at 126.
- **The price is limited:** a school's ranks may have cost 30% of the experience earned for level II and 10% for each
  level after it. These two are figures to replace, as the shares are.

The level at which he has the ranks (`SwordsmanSpendTests`):

| The bot's round | II | III | IV |
|---|---|---|---|
| `sword` | Item at 5 | Item at 18 | Item at 32, or at 26 with his own Item Enchantment Mastery up |
| `all`, `tusker` | from creation | Item at 13 | Item at 22, Creature at 26 |
| none | none asked | Life at 22, Creature at 26 | Creature at 37 and Life at 38, or at 27 and 40 with his own Creature lines up |

The test's sheet pays for the shield as for a piece of clothing. With one piece fewer the same test gives IV at 30 under
`sword`, and III at 10 under `all` and `tusker`.

With no round of the bot his whole mana is his bare Self, 14 at level 9 and 27 at 17. That holds neither Impenetrability
II (40) nor Armor Self II (30), and by 17 his shares have brought both skills there. The log names each level that waits
for mana (`xp: push: ... waits`).

**The scrolls follow the ranks.** The learn plan ([session.md](session.md) section 68) buys the lines of his own profile,
each level when he lands it three times in four on the skill the round leaves him. Under the `sword` round that is
Impenetrability II at 5, III at 18 and IV at 31, and his own school masteries from 26. Heavy Weapon Mastery Self stands
in the scrivener catalog as a line only his role learns (`role_lines`).

**What waits for a figure.**

- **His sword's own requirement.** A Minor Atlan Sword asks for 325 raw Heavy Weapons (SELECT `weenie_properties_int`
  types 158 to 160 of 46091). The shares bring it at level 62 under a round of the bot's and at 61 without one. No
  rule buys toward it, as one does for a mage's wand (`TODO(fighter-wield-spend)`).
- **Arcane Lore and Run past the 0.5%.** A mage's rules weigh their ranks against the same experience in her magic. A
  sword skill has no such worth yet, so for him both rules buy nothing and say so once a session
  (`TODO(fighter-spend-worth)`).
- **Every armour line at once.** From level 32 on his mana does not hold them all up at home: 4 to 7 of 20 stand there
  ("His own buffs"). Impenetrability and Bludgeon Bane come first, on what he wears and then on the shield.

The same data grows a build of his offline (a build file with `plays_as` fighter, [dungeon-fit.md](dungeon-fit.md)) and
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

**The level up job has no swing yet** (`TODO(swing-fight)`). Its fight enters the magic mode and casts war spells
(`FightScenario`, the stage `mode-magic`), so on the ground it would fail by name and leave him there. The job therefore
asks the fight station before the way out (`IStationFactory.Refuses`), and the run ends in town as `failed:fight:no-swing`.
The stops before it are made: the bind, the buff bot's round and a town trip that is due.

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

**One wand stays in the pack** (`CharacterRole.CastersWanted`), for his own buffs ("His own buffs"). Nothing else of his is
a cast (`CharacterRole.CastsInTheField`), so no trip is made for tapers, scarabs, mana potions or a scroll. A visit made for
another reason buys the scrolls, and the tapers and scarabs his own buffs burn until the next planned one (`BurnPlan`). The
Platinum Scarab the bot asks for from level 60 is stocked as a mage's is.

Two more things ask for a caster in the hand and fail by name for him: a quest's own fights, and lighting a piece of gear.
He learns no recall (`ScrivenerLearnPlan.LinesFor`): one in the book would be tried on every way home.

## His own buffs

He casts what the buff bot's round does not hold: the armour lines, on what he wears and on the shield. With no round he
casts every line his skills allow. The pass is the buff cycle's, as a mage's is: its mana, its rests, the level of each line
and their order (`BuffCycle`). His own is the way to the wand and back, and the shield.

**The order.** A caster cannot be in the hand beside a weapon or a shield (`Player_Inventory.cs` `CheckWeaponCollision`), so
`CasterSwap` frames the cycle for every caller of it: at home, in the ground, after a death and on a trip.

1. The run of swings ends, then peace, the shield to the pack, the weapon to the pack, the wand in the hand, the magic mode.
2. The lines on himself, then the armour lines on what he wears.
3. Each armour line once more, at the shield in the pack.
4. Peace, the wand to the pack, the weapon in the hand, the shield on the arm. The fighting stance waits for a fight.

The swap begins at the first line that is really cast, so a pass with nothing due moves nothing. It asks for two free slots
in his packs and says so by name when they are not there: the server takes a piece off before it looks for the room
(`Player_Inventory.cs` `DoHandleActionPutItemInContainer`).

**The shield in the pack.** An armour line cast at himself reaches what he wears and nothing else (`WorldObject_Magic.cs`
`TryCastItemEnchantment_WithRedirects`), and the shield is off his arm by then. A shield in his own pack is a target the
server takes (`Player_Magic.cs` `GetTargetCategory`, `VerifyNonComponentTargetType`). Such a cast costs the line's bare
mana, with nothing added for the pieces he wears. Its time runs in the pack as on the arm (`Container_Tick.cs`), and the
ledger counts it by the shield's own id (`ArmourBuffLedger`).

**What is due.** His fight is stopped only for a line a pass begun then could cast (`BuffCycle.RebuffDue`): a wand is held
and his packs have room for what comes off, his skill, his maximum mana and his components allow a level of the line, and the
mana pays for the lines due or is full. With no wand or no room he goes on without the lines, and the log and the panel say why.
The pass casts what the mana pays for and ends. He never stands with the wand in his hand for mana to come back; the
lines left are due again when it is back.

**Where it runs.** Only where nothing can reach him: no creature that can attack within 24 m, no attack heard for 10 s, and
no target held by the server (`SwapQuiet`). A mage's fight refreshes her lines between two kills. His stops for the pass once
it is quiet, and until then the panel says why the buffs wait. What attacks in the middle ends the pass: he takes weapon and
shield back and fights, and the rest is cast later.

**A swap that was cut** leaves nothing wrong. When the pass is gone with the wand still in his hand (a watchdog, a retreat or
an order ended it), or the server refused a piece on the way back, weapon and shield come back before anything else runs
(`AutopilotScenario.OwnPass.cs` `HandsComeBack`). After a crash, a sign-out, a stop or a death the start audit, the worn restore
and the death's own steps do it. All of them run `HandsRun`, which empties the hand of the wand and fills both hands ("What his
hands hold"). A swap the server refuses ends the pass, not the run, and its lines are not due again for 900 s
(`buff_pass_wait_seconds`). The memory of the worn set takes nothing while a swap is open, so the wand is never remembered as
his gear.

**The cost,** over an hour, two lives of a line (1,800 s), from full mana under the `sword` round, each cast at the server's own
seconds and none a fizzle. Mana comes back at its base rate of 1 in 5 s, and stamina not at all, for his swings take what does
(`SwordsmanOwnBuffsTests`). A swap both ways is six moves of the hands and 0.8 s.

| Level | Passes | Seconds in all | The longest | Buff casts | Lines that stand after a pass |
|---|---|---|---|---|---|
| 5 | 9 | 35 | 5 | 12 | all 4 from 357 s on |
| 5 and 10, with no round | 0 | 0 | | 0 | none: no line fits a maximum of 11 or 17 mana |
| 18 | 10 | 44 | 9 | 15 | all 5 from 454 s on |
| 18, with no round | 9 | 26 | 3 | 9 | 3 of 5: two fit no level in 32 mana |
| 32, at home | 9 | 45 | 13 | 18 | 4 to 7 of 20 |
| 32, in a ground whose creatures bludgeon | 9 | 48 | 13 | 19 | all 8 from 1,173 s to 1,712 s, then 6 or 7 |
| 32, there, with no round | 17 | 57 | 11 | 22 | 7 or 8 of 8 from 899 s on |

Stamina to Mana pays for part of it at 18 and 32: of his stamina 34 of 112 and 23 of 189 are left at the end of the hour.

`own_buffs = off` in the settings file turns the pass off, and the bot's round then stands alone.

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
| 20 to 39 | Tusker Abode | the entry 22654 admits from 20 |
| 40 on | Tusker Barracks | the entry 22661 admits from 40 |

The simulator chose them: `tools\fight-sim.ps1 rank`, on Hazzard grown to each level with the bot's round, his plate and the
weapon of that level. Each cell is the experience an hour of swinging alone, with no walk and no rest, and how often the
ground's usual pack kills him with no heal counted.

| Ground, pack | 20 | 30 | 40 | 60 |
|---|---|---|---|---|
| Tusker Abode, 4.5 | 3.92 M, 4.4% | 8.09 M, 0% | 9.52 M, 0% | 11.43 M, 0% |
| Tusker Habitat, 5.7 | 3.10 M, 90.2% | 7.34 M, 0% | 8.99 M, 0% | 10.95 M, 0% |
| Tusker Quarters, 5.4 | 2.21 M, 100% | 7.24 M, 0% | 9.99 M, 0% | 12.45 M, 0% |
| Tusker Barracks, 10.3 | shut | shut | 13.20 M, 0% | 17.45 M, 0% |
| Tusker Holding, 10.9 | shut | shut | shut | 17.45 M, 0.2% |
| Tusker Armory, 9.4 | shut | shut | shut | 8.85 M, 97.3% |

- **The Habitat and the Quarters are no steps of their own.** The Abode pays more than the Habitat at every level, and more
  than the Quarters at 30. The Quarters' 5% at 40 come when the Barracks open. They are the Barracks' alternate.
- **The Armory is not for him.** One Armored Tusker takes him 33.1 s at level 60, and its usual pack is 9.4.
- **Matron Hive North** (landblock 0x6347, from 60) ranks above the Barracks: 22.59 M an hour and 0%. It has no ground
  profile yet: `TODO(fighter-matron-hive)`.

Each rung's `move_on` figures come from the same rankings (`sources.move_on` in the file).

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

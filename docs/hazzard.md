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
| Buffs of his or her own | the climber's lines | the same, without the wand's, the loyalty line and those that serve only casts, and Heavy Weapon Mastery for War Magic Mastery |
| Kept aside in the pack | war casters and a caster's great cantrips | no caster, and a fighter's great cantrips |
| Wands held | two, one of them in the hand | one, in the pack |
| First armour | the starting chest's robe | the starting chest's plate ("His first armour") |
| Casts in the field | yes | no: his own buffs and the spell for his stamina alone, with sword and shield put away ("His own buffs", "His stamina") |
| Heals in the field | Heal Self, drains and health drinks | healing kits and drinks ("How he stays alive") |
| Way home | Lifestone Recall | the /lifestone command |
| Rest before a pull | by her ground and her mana | under 30% stamina or 50% health, up to 75%; the spell shortens it ("His stamina") |
| Asked of the buff bot | `all` | `sword` (`buff_bot_word` in the settings file, and `--autopilot-buff-bot-word` over it, name another round) |

Three rules follow climbing a ladder, not being a mage: cheat-free, the buff bot's bank and the level up job itself
(`CharacterPolicy.PlaysLadder`).

**His panel, his chat and his status file say "he".** The word comes from the gender the server sends, never from the role
([session.md](session.md) section 212). Where his reason is another than a mage's, the sentence takes the fact at hand: the
plate in the Pathwarden's chest, the lifestone command, the buffs his tapers are for.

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
| 32 | Shield specialised by a warden's gem | 2 | 70 of 70 |

- **Shield and Healing come first** because their gear is given once, with the creation: the starter pack of each trained
  skill is `starterGear.json`'s (ACE `PlayerFactory.cs` 225-300). Shield gives the Round Shield (93), Healing the Handy
  Healing Kit (628), Item Enchantment the Training Wand (12748) and the Foci of Artifice (15269), and Heavy Weapons, for
  an Aluvian, the Training Dirk (12739).
- **Item Enchantment** casts the armour and shield lines the buff bot leaves to the character.
- **The level up job trains the next two** in this order (`SkillCreditPlan`).
- **Shield is specialised at 32:** he goes to the Shield Warden at Asheron's Castle for the gem, and nothing is bought before
  it unless two trips there fail ([session.md](session.md) section 80, "Specializing a skill").
- **What the credits hold after that banks:** Alchemy is trained only when a job needs it, as a mage's is.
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
- **What stands on him counts:** the bot's Focus, Willpower and masteries where its round casts them, his own Focus and
  Willpower where it does not and he knows them, what a worn piece casts on him where that is stronger, and the 5 points
  an Aluvian has on every skill (`PlayerFactory.cs` 543-548). The helm of his first armour casts Focus Self II and
  Willpower Self II, 15 points each.
- **His mana must hold the cast.** No rank is bought for a level that costs more than his whole mana. Impenetrability is
  the dear one: the server charges it by the clothing and armour he wears (`Creature.CalculateManaUsage`,
  `Creature_Magic.cs`), 20 and 4 a piece at II, 30 and 6 at III, 40 and 8 at IV (the spell table). With seven pieces on,
  IV costs 96. It would charge a worn shield too, but his lies in the pack while he casts. No share of his names Self or
  Max Mana, so his whole mana is small: 51 at level 5 with the `sword` round's Willpower up, 72 at 18, 106 at 31 and 194
  at 126.
- **The price is limited:** a school's ranks may have cost 30% of the experience earned for level II and 10% for each
  level after it. These two are figures to replace, as the shares are.

The level at which he has the ranks (`SwordsmanSpendTests`):

| The bot's round | II | III | IV |
|---|---|---|---|
| `sword` | Item at 5 | Item at 18 | Item at 30 |
| `all`, `tusker` | from creation | Item at 10 | Item at 20, Creature at 26 |
| none | Life at 10, Item at 14 | Life at 21, Item at 22, Creature at 26 | Creature at 34, Life at 35 and Item at 40, or at 33, 34 and 35 with his own Focus and Willpower up |

With no round of the bot it is his mana that decides: Armor Self II costs 30 and Impenetrability II 36 on four pieces, and
the helm's 15 points are the part that pays them. The log names each level that waits for mana (`xp: push: ... waits`).

**The scrolls follow the ranks.** The learn plan ([session.md](session.md) section 68) buys the lines of his own profile
and no other: his buffs, and the two lines that give him stamina and health ("His stamina"). A spell for a creature, a
recall or a mana line is never planned, whichever rule files the shop's scrolls (`CharacterRole.Casts`,
`EverySpellVerdict.NotCast`), and a scroll of one from a corpse is neither kept nor read (`ScrollKeepRule.OutsideKit`).
Each level is due when he lands it three times in four on the skill the round and his worn pieces leave him, as the ranks are
counted (`BuffReach.WalkUnder`). Under the `sword` round that is Impenetrability II at 5, III at 18 and IV at 30, and the
two life lines I at 9, II at 10, III at 24 and IV at 38. With no round the helm he starts in brings the Life lines' II at 10
and Impenetrability II at 14, and their III at 21 and 22: the levels their ranks come at (`SwordsmanLearnPlanTests`).
Heavy Weapon Mastery Self and Health to Stamina Self stand in the scrivener catalog as lines only his role learns
(`role_lines`).

**The lines that serve only his casts are not his:** the three magic masteries, Mana Mastery and Mana Renewal
(`BuffProfiles.Swordsman`). Each asks for the wand in his hand and changes no blow. Without them an hour at level 32 under
the `sword` round has 8 passes for 11 and 34 s for 50 ("His own buffs"). Item Enchantment Mastery would bring Impenetrability
IV two levels sooner: at 28 its chance is 0.83 with the mastery and 0.26 without, where III has 0.92. No armour line falls
under 0.75 as a whole, and a blow over the hour is the same within 0.1 of a point.

**What an errand of his asks is bought before the shares,** as a mage's wand is: the skill its reward asks and the skill of
its roll ("His goals").

**What waits for a figure** is Arcane Lore and Run past the 0.5%. A mage's rules weigh their ranks against the same
experience in her magic. A sword skill has no such worth yet, so for him both rules buy nothing and say so once a session
(`TODO(fighter-spend-worth)`).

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
does under 12 percent more (`cheaper_swing_percent` in his settings file). Over his four sheets below and twelve creatures
(ten of his ladder, the Silver Tusker and the Olthoi Swarm Worker) that is 40 of 96 choices, each for 1 stamina and not 2.
They give up 7.3 percent of the damage a second on average, 9.9 at most. By the simulator's rows of the 36 where he does at
least 1 health a second, a kill takes 0.4 seconds longer and 2.8 stamina in place of 4.7. The full bar would drain him by
0.21 to 0.67 stamina a second, net of what comes back in a fight; the cheaper swing takes 0.28 at most, and at some sheets
he gains.

The answer is the swing, the runner-up, his mean kill in swings, seconds and stamina, what the swing takes of his stamina a
second (`SwingAnswer.Drain`), and one plain sentence of why. The kill starts with the stamina he has. Out of it, ACE reads
his bar as empty when a swing starts and when it strikes, and the bar does not refill: he does a weak thrust, and a
heartbeat pays for a better swing or two (`SwingMath.Kill`). At no stamina the choice is made between those weak swings.
What attacks on him cost him, 1 stamina each at most, is not in the figures.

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

**The fight back** on a walk, a trip and a quest's steps (`Skirmish.Swing.cs`) swings by a hunt's own choice and run, and
the corpse trip's fight is a hunt's. He takes first what he can swing at from where he stands and stays with it until it
falls; one out of his reach he walks up to, and runs past after 10 seconds of going after it without a swing and without
coming a metre nearer. What he gives another attacker or a heal is not counted (`SwingPatience`). One he ran past he fights
again when it hits him from within his reach. The 10 seconds are the mage's too
(`Skirmish.FightBackDecisionSeconds`). The walk goes on, or another station's begins when his was dropped in the middle,
once the run is over and the server holds no target. What the two fights ask alike is written once: `SwingHand` has his
reach, the request, when the way to a creature ends or is planned again and what follows a run, and `FieldStamina` has the
drink in the middle of a fight.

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
- **Where the target stands** is the server's word (`LivePositions.OnServer`). The body the client draws lags a fast
  creature: a tusker that ran round him at 16 m/s was drawn beside him while the server's report, a fifth of a second old,
  had it 11 m off, and the swing he asked for sent him after it (Dora's run `d12-e`, 2026-12-24 13:25:59Z). So the last
  report counts while the body stands farther
  from it than anything runs in the time since (18 m/s). The server sends no report of a creature that keeps to him, and its
  body answers.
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

### How a hunt goes

He hunts in the level up job's own fight (`FightScenario`). What a swing needs beside it is in `FightScenario.Swing.cs`. The
tour, the size of the groups he goes to, the wall behind him, the emergency, the corpses, the loot and the storeys are a
mage's rules, with his reach and his kill time in them.

- **He looks** for creatures within 60 m (`swing_search_metres`), where a mage looks as far as her bolt flies. Before his
  first swing with a weapon whose figures are not known he has it appraised, and waits 3 s for the answer at most.
- **He walks up to one** by a planned walk, to 3 m in a clear line. The way is planned again when the creature has moved a
  quarter of the distance between them, a metre at least. The way does not keep clear of the creature he goes to. He gives
  one up that eight plans in a row bring him no nearer to.
- **What is far round on foot he leaves to the tour.** From a bridge he sees a drudge 6 m below that is 88 m away on
  foot. When the way between two rooms is over twice the line between them (`GroundTour.FarRound`), the pick passes the
  creature over, unless he can hit it where he stands. The tour goes to it in its turn, the nearest on foot first, and
  waits for no respawn that is far round.
- **He swings** with the swing chosen for that creature, chosen anew at each start of a run. He keeps a target while he can
  hit it. A change of target first stops the run and waits for its end. So does every end of the fight. A swing first waits
  for his body to stand, 3 s at most: the server refuses one in the air (`Player_Melee.cs`, `IsJumping`), and begins none
  for one that walks.
- **The emergency is read each frame,** also in the middle of a run: a heal, a drink, a way out and a death come before the
  next swing. A kit or a drink is sent at once, since the server takes it beside a swing (`Healer.cs` 46-171). The swing under
  way still lands, and the next one ends the run ("A run of swings"). Then he swings again at the same creature. While the server
  holds a target nothing else attacks, begins a walk or changes his hands.

Each end of a run has one answer:

| The run ended because | What he does |
|---|---|
| the target died | waits for the server's notice, counts the kill, then the corpse as ever |
| the target is gone | looks for the next one |
| a kit, a drink or a change of target came between | looks again, and swings on when his hands are free |
| the target went out of reach | walks after it. After two runs without a swing he sets it aside |
| the server refused twice | sets it aside |
| the server did not answer | peace and the stance again, once. The second time the fight fails by name (`swing-stalled`) |

**What he sets aside** he does not pick again until it moves a metre or stands in his reach, for 120 s at most. After three
times without a swing at it only his reach brings it back. The log gives the reason.

**Who counts as on him.** The server names an attacker by its kind alone. Of a kind that strikes only in melee, the race
that decides whether he stays counts the ones within melee reach or, when that is more, the fewest that make the attacks he
hears (`KindIncoming.OnHer`), however long the fight has gone on. The ones that sleep in reach are not on him: in the
Tusker Cave 17 lay within 40 m. For the war mage a kind whose attacks span the ten seconds of the measure still counts
whole.

**How many at once** is the group rule's answer (`PullOnPurpose`): all their blows on him against his health and his
stamina, for as long as he takes to kill them one after another. The kills take stamina by the swings they need, the
attacks on him take some ("His stamina", below), and his heartbeat gives some back. Once it is gone his defense and his
power read 0: every attack hits him, and his kills take longer. The race is walked creature by creature as they fall
(`RaceStamina`), and his health must hold two things to the last one:

- the largest hit, with all of them on him to the end. That is the margin for bad luck;
- as they fall, what those that still stand deal him over the seconds of the way home. That is a reserve he fights on, and
  not what the way home costs ("The way home is the /lifestone command", below).

What his pack can heal is in it as a stock (`HealStock`): the uses left in his kits and his health drinks, each at what
one gives on average. He takes to them at the line he heals at ("What heals him", below). Each use costs him the swings
of its seconds and some stamina, and none goes that would take the last of that. After the last use he falls as he would
without. At level 12 he takes on 4 Goldenback Tuskers with no kit and 5 with one use or thirty. At 60% of his health he
takes on 4 Crimsonbacks with no kit, 6 with one use and 7 with thirty (`SwingPackTests`).

A stamina drink costs him the health of its seconds. In the fight he is in, and on the way out of it, the race heals that
back with the kits before he swings on, as he does it (`RaceStamina.HealsBack`). A fight he can still leave alone counts
that health as gone: it is its reserve for bad luck.

The hunt asks it before he goes to a creature (`FightScenario.GroupRule`), for that one and those its call wakes, with his
health and his stamina as they are then. The walks ask it for what stands in their way.

- **What is too much for him now** he leaves alone and rests for ("Before a pull", below).
- **What he would not outlast from a full bar either** he leaves alone, and does not rest for it.
- **A pull larger than any he survives there** he leaves alone unasked, and does not rest for it. The rating counts the
  pulls of his ground as the hunt does, and promises him none he does not survive ([rating.md](rating.md), "On a
  ground"). On his two sheets at level 32 the largest is eight in the Tusker Cave, nine in the Tusker Lodge, and two or
  three in the Tusker Abode (`h19-own`, `h18-own`).
- **What attacks him** he fights back, whatever the rule says.
- An answer stands for a second. The tour does not lead round what he leaves alone.
- **On his way to one that has not seen him** he asks it again. Others may have come to it since, or come into sight. When
  they are too much with it, he drops the walk and chooses again.
- The log says why he goes to a creature, and why he leaves one alone.
- `fight_group_rule = off` in the settings file turns the question off at the hunt's pick. `fight_rated_pulls = off`
  turns off the limit alone, and his ground is then rated with every pull of it.

`SwingPackTests` holds the rule with every figure read from the live state. The deaths are the simulator's (`fight-sim
packs`, 2,000 fights each) for him as he stands at the level, with the bot's round, no heal and no more than he can
carry:

| Level | Creature | Kill, s | The rule takes on | He dies in | And in |
|---|---|---|---|---|---|
| 12 | Male Tusker (11) | 3.7 | 10 | 0.4% | 19.9% of 11 |
| 12 | Tusker Crimsonback (1627) | 5.6 | 6 | 0.5% | 4.6% of 7 |
| 12 | Goldenback Tusker (235) | 7.0 | 4 | 1.0% | 17.1% of 5 |
| 35 | Olthoi Swarm Worker (24306) | 16.5 | 4 | 0.0% | 0.7% of 5 |
| 35 | Tusker Guard (1629) | 8.9 | 9 | 0.0% | 3.4% of 10 |
| 35 | Armored Tusker (11540) | 72.9 | 2 | 0.0% | 1.8% of 3 |
| 35 | Tusker Redeemer (22520) | 6.3 | 12 | 0.0% | 0.0% of 13, 8.4% of 14 |

**What he carries counts.** Over 100% of what he can carry ACE takes from his Melee and Missile Defense, down to nothing
at 200% (`Player.GetBurdenMod`; `DefenceRead.LoadFactor`). The simulator's deaths here are those of one with the Melee
Defense that is left at 125% (`fight-sim packs --set`):

| Level | Creature | The rule takes on at 125% | He dies in | And in |
|---|---|---|---|---|
| 12 | Tusker Crimsonback (1627) | 3 | 0.0% | 3.3% of 4 |
| 12 | Goldenback Tusker (235) | 2 | 0.0% | 2.1% of 3 |
| 35 | Tusker Guard (1629) | 5 | 0.0% | 0.9% of 6 |

**What a creature does to him** is a mage's read (`LiveFightLine`) with what he holds in it (`SwingDefence`): his weapon's
share of his Melee Defense, and his shield. A shield's level counts up to half his Shield skill, or all of it when that is
specialised (`Creature.GetShieldMod`). Some creatures and some weapons pass it, in part or whole: the creature tables say
which (`IgnoreShield`). It covers his front half alone, and a blow from behind is not counted here. The simulator puts the
attacker behind him with `--behind` ([fight-sim.md](fight-sim.md)).

**A swing carries him.** Its motion holds the target (`Player_Melee.cs` 420, `StickToObject`), and the client glides his body
up to it, as retail's does. A swing from 4 m at a creature inside a cell the walk may not enter would carry him in. So one
that stands there is swung at only when the glide stays out of that cell (`SwingHand.CarriedInto`). Else he steps to
where it does, or drops the creature by name.

**What only a caster does is passed over,** and the log says so once a fight: the choice of a bolt, a vulnerability, the
drains, stamina turned into mana, a pull by a bolt, a second bolt in flight and buffs cast in the field.

**He leaves town for a hunt by himself,** for the ground the live rating picks ("Where he climbs"). An order sends him to
another: `pwsh -File tools\order.ps1 -Run hazzard hunt <ground> kills <n>` ([commands.md](commands.md)).

## How he stays alive

The rules that keep a mage alive keep him alive too: the emergency in a fight, the guard on the road, the vitals keeper
between two states, the rest before a pull and the way home. What differs is what they may use, and that is data on the
role: he casts nothing in the field, so a healing kit or a drink stands where she casts.

**What heals him** (`FieldHeal`). A kit and a drink are known by what the server says of them (`Remedies`): the Healer or
the Food flag of the object, and the vital and the boost of its appraisal. There is no list of ids.

| | Chance | Gives | Seconds in peace | Seconds in a combat stance |
|---|---|---|---|---|
| Healing kit | his Healing and the kit's boost, times 1.1 trained or 1.5 specialised, against twice what he is missing, 1.1 times that in a combat stance (`HealChance`) | 20 to 50% of his Healing times the kit's share, twice that one time in ten; a fifth of it goes off his stamina | 1.47 | 2.33, and the stance stays |
| Drink | always | its boost | 0.73, then 0.73 back | 1.34, then 1.34 back: the server takes him to peace and back |

The formulas are `Healer.cs` and `Food.cs`, a drink's order of motions `Player_Use.cs` `ApplyConsumable`, and the lengths
the human motion table's (`RemedyTimesDatTests` reads them from the dats). At no stamina a kit heals nothing.

- **The pick** takes the kit that heals the most a second, by the rule a mage's heals have (`HealPick.Sustained`). The kit
  goes first and the drinks are kept, as hers are beside a cast (`HealthDrinks.Reserve`): a drink goes when no kit can heal,
  when the next hit kills, or when he would not live to the end of the kit's motion. In the last two the kit still goes
  when it is likelier to save him (`FightHealPick.SaveChance`). Out of a fight a kit under `heal_kit_chance_percent` (70)
  leaves the turn to a drink, and one under 30% does not go at all, as with a mage's keeper (`RecoveryRules`).
- **Under attack no kit takes the last of his stamina** (`FieldHeal.Spares`). At none every attack lands, and with many on
  him that takes more than the next uses give back. He swings on. A drink takes no stamina, so it waits for none, and the
  race holds none back for it (`HealStock.KitShare`).
- **A stamina drink then goes first, and the kit after it** (`FieldHealPick.StaminaFirst`), before any health drink, where he
  lives through its motion. With so many on him that more lands at no stamina than a health drink gives, the health drinks
  only put off his fall. With no stamina drink left he takes a health drink, or swings on until the spell pays for a kit.
  The fights played for this rule and the one above are in [session-log.md](session-log.md), "The swordsman's heals".
- **The last use** of a kit and the last drink are named in the log.
- **His line** is hers: 60% of his health, more when he is hit hard, and the heals go on to 85% (`FightEmergency`). It also
  stands over the largest hit of the hostile creatures near him and what lands while a heal is on its way, since one hit can be a
  large share of a small health (`HitsInFront`). And it stands over what three kits' time can cost him with bad luck, up to the 85%
  (`FightEmergency.LuckSpreads`): the harder the fight, the earlier he heals. The table below says what that is worth. While
  hits land and his health is at those 85% or over, the next swing goes before a kit: a line as high as all his health would
  else have him heal every scratch.
- **A leg of the hunt's tour** is dropped for the kit or the drink he would use now, as a mage's is for a drain in reach
  (`EmergencyDropsWalk`). With an empty pack he walks on.

**What the earlier line is worth.** `KitLineWorthTests` works out a minute of a steady loss with ACE's kits (`Healer.cs`
`DoSkillCheck` and `GetHealAmount`), in hits of 5, 15 and 25% of his health, at his level 12, 20 and 40 sheets with the
Handy, the Gifted and the Peerless or the Gifted kit. The loss is a share of what the kit heals a second. A death counts
twelve minutes, and "worth" is the time he swings of the time that passes:

| Loss, of the heal | Deaths a minute, 60% line | With the luck | Worth, 60% line | With the luck |
|---|---|---|---|---|
| 0.08 | 0.3% | 0.2% | 91 | 92 |
| 0.15 | 2.8% | 0.5% | 71 | 78 |
| 0.25 | 13.0% | 2.8% | 42 | 57 |
| 0.35 | 29.9% | 8.7% | 23 | 36 |

Over the four losses the four spreads of luck it stands on are worth 65.7. Two are worth 62.2, three 64.6, five 65.2.

What the creatures of his first grounds do to him, by `fight-sim matchup` on him grown to the level (`--build-buffs bot`),
in his plate, with the Academy Dirk and the Round Shield (at 20 the Sword of Lost Light and the Superior Shield):

| Level, health | Creature | Its largest hit | Health a second | The same at no stamina | His line |
|---|---|---|---|---|---|
| 5, 33 | the Redoubt's drudges (7, 192, 940) | 1 | 0.00 | 0.01 to 0.04 | 19.8 |
| 10, 51 | Male Tusker (11) | 4 | 0.08 | 0.55 | 30.6 |
| 12, 61 | Tusker Crimsonback (1627) | 8 | 0.22 | 1.03 | 36.6 |
| 20, 104 | Tusker Redeemer (22520) | 4 | 0.10 | 0.67 | 62.4 |

Before his first experience is spent his own health is 5, half his Endurance (`ClimberHealthRule.BaseHealth`), and his line
then 4.25, its top of 85%. In his plate the simulator gives him 25 at level 1, a line of 15, and a drudge's largest hit is 1.

**On the road** the guard uses the same line and the same pick (`AutopilotVitalsGuard`). It does not rest him. That is the
vitals keeper's, between two states and in the survival layer's wait, which begins under 50% health with nothing hostile
near and ends at 80% (the ladder's `survival`): it uses a kit or a drink, and with neither, or while the server refuses
them, it lies him down. ACE gives back three times as much lying as standing (`Creature_Vitals.cs`).

**With an empty pack** he fights on, and the trip for more waits for the fight's end ("What he carries"). The guard reads
the race with no heal, and only a race that is lost asks for the way home: having no kit is no danger beside a creature that
scratches him (`RetreatInput.PackHeals`). A mage's hunt stops at a health line for a heal in place. His does not when the rest before a
pull begins at that line or over it: with nothing in sight he lies down where he is (`AutopilotScenario.UpkeepDue`). No line
of mana holds him or sends him home (`SurvivalInput.SpendsNoMana`).

**His stamina.** At none ACE reads his power bar and his defense as 0 (`Player_Melee.cs` `PowerLevel`,
`Creature_Combat.cs` `GetEffectiveDefenseSkill`). A swing costs 1 or more, and a hit on him 1 (`Player.TakeDamage`). An
attack he evades costs 1 too, unless his Endurance spares him that one (`Player.OnEvade`, `SwingDefence.Spared`): in
none at level 12 and in 9.3% at 35, by his own Endurance of 31 and 95. The forecast of a fight counts what is spared
(`LiveFightLine`), and so does what he needs until a drink is down (`FieldStamina`).

- **Before a pull** he rests with his stamina under 30% or his health under 50%, and stops at 75%:
  `pull_rest_stamina_percent`, `pull_rest_health_percent` and `pull_rest_until_percent` in the settings file, the third never
  under the other two. A mage's rest follows her ground and her mana, and he has no mana half. What ends it early, a hit or a
  creature in sight, holds until he is on his feet. A creature that he leaves alone ("How many at once", above) ends none: he
  rests beside it on his feet. For one that is only too much for now he rests from anywhere under the third line, until he
  would outlast it or both are back there.
- **With nothing on him the spell goes first,** then the rest, and a drink only where he may not lie down
  (`StaminaWays.Choose`). The rest before a pull and the vitals keeper of every walk, trip and quest ask the same rule. Below.
- **In a fight** he takes a stamina drink or a stamina kit when the next swing would leave him none, the attacks on him until
  the drink is down counted (`StaminaNeed`). A creature that falls before that asks for none. With nothing left to drink the
  spell goes where the race calls for it. Below.
- **Whether he can win** counts it, for a group before he goes to it and for the creatures on him now ("How many at once",
  above). The stamina drinks in his pack count too, each with its seconds, in which he neither swings nor heals
  (`RaceStamina.Drinks`), and the spell where it decides (`RaceStamina.Spell`). The way home is priced with the stamina that
  is left for it.

**He turns health into stamina, heals himself and fights on** (`SecondWind`; `stamina_from_health` in the settings file, on
unless it says off). Health to Stamina Self takes half his health, up to the level's cap, and gives it back as stamina
(`WorldObject_Magic.cs` `HandleCastSpell_Transfer`; the rows of `ace_world.spell` are in `BuffStatMods.HealthToStamina`).

- **The move between fights:** the wand in his hand, the spell, again while it still pays, sword and shield back, then healing
  kits until his health is at 85%, or at the vitals keeper's own line on a walk. With the wand still in his hand Heal Self
  goes in place of a kit where it heals more a second, the stamina a kit costs counted, and the mana pays the next cast too.
- **What it costs in kits.** Health that nothing gives back at once comes back lying down, at 0.18 a second against 1.8 of
  stamina before his attributes and enchantments (`VitalsPolicy.Regen`), so a cast is worth its time only with a heal behind
  it (`WindInput.Repays`). Half the uses of a full kit are kept for his fights, ten of a Handy Healing Kit's twenty: between
  fights the spell spends what he holds over that, and with no use free only as much health as Heal Self repays. In a fight
  for his life it may spend them all (`SecondWind.Uses`).
- **When.** Where his own buffs may be cast: nothing that can attack him within 24 m and no attack heard for 10 s
  (`SwapQuiet`). In a rest that begins sooner he lies down all the same, and gets up for the spell once it may go. A rest that
  begins for his health alone asks for no spell. An attack or a creature that comes within the 24 m ends the move: the cast in
  flight finishes, and sword and shield come back.
- **Which level.** The one that spares the most seconds of rest for each point of mana, its chance and what a fizzle costs
  counted (`StaminaWays.Pick`). Mana is what runs out over an hour, so the first level, with 4.5 stamina for a point of
  mana, goes until half his health is well over its cap of 50. None is cast that would leave him no more health than the
  largest blow of the creatures he saw here, or saw last, as he fights with his shield (`SecondWind.LargestBlow`). Here is
  his own landblock, outdoors with the ones around it: the client still knows what stood outside the portal. Before he
  has seen any he casts none. A change of hands is priced at a running average of those he has made, so one slow answer of
  the server does not price the spell out.
- **Mana.** The lines of his own that take something off a blow go first (`BuffPasses.ManaOwed`), and so do Rejuvenation and
  the mastery of his weapon. That is what the due ones need and what those that stand will need as they come due, less what
  comes back until then: each finds the mana it would have found without the spell. The log says when they stop it. The
  other lines wait for what is left, since all of them together ask for several times his mana. In a fight for his life
  nothing goes before the spell.
- **Before a kit** on a walk, where his stamina is under a fifth of the health he misses: a kit takes that much of it, and at
  none it heals nothing.
- **What it takes is no hit.** `OwnHealthSpent` keeps the count, and the health trend adds it back. Its readers want three
  things. The lines that break off what he does (the emergency line, the guard, the retreat, the survival layer, a trip's
  fight, a fight station) read the health he had before, but only while the move runs, since it heals him itself. Once it is
  over, healed or cut short, they read what he has. What weighs a fight (the race, how many he takes on, a heal in a fight)
  reads what he has at all times; a cast on its way the race counts itself. What counts how low others brought him (the
  comfort of a ground, `health_min`, `vitals_min`) reads the health from before until it is healed or something attacks him.
- **Without** the spell, the wand, the components, the mana or the room in the pack he rests as described above. After a swap
  or a cast that failed the next try waits 60 s.

With his own buffs, a full bar of health and mana, none of stamina and a Handy Healing Kit (the simulator's `her` and
`matchup`; the largest blow is Tusker Crimsonback's at 12, Tusker Redeemer's at 20 and 30, Tusker Guard's at 40 and 60):

| Level | Health | Largest blow | Cast | Takes, gives | Seconds with hands and heal | A rest for the same |
| --- | --- | --- | --- | --- | --- | --- |
| 12 | 48 | 43 | none: it would leave him 24 | | | |
| 20 | 92 | 29 | I | 46, 41 | 5.0 | 17.7 s |
| 30 | 132 | 23 | I | 50, 45 | 4.6 | 19.4 s |
| 40 | 158 | 24 | I | 50, 45 | 4.4 | 19.4 s |
| 60 | 194 | 19 | II | 97, 97 | 5.6 | 43.1 s |

Two hours of hunting by this code under his own buffs, with 0.97 stamina a second gone in his fights (`SwordsmanStaminaHourTests`
holds that figure and prints these):

| Level | He fights, with the rest alone | With the spell | Casts an hour | Uses of a kit an hour |
| --- | --- | --- | --- | --- |
| 20 | 64.0% of the time | 68.9% | 37 | 37 |
| 30 | 64.0% | 67.9% | 19 | 19 |
| 40 | 64.0% | 66.8% | 12 | 9 |

His lines stand as long either way at 20 and 30: Impenetrability on what he wears for 92% and 89% of the time. At 40 it is
84% with the spell for 86% without, and a blow then takes 4.20% where it took 4.14%. The kits there never run out. The ten
free uses of one Handy Healing Kit last 16 minutes at level 20, 32 at 30 and 67 at 40.

**In a fight the race decides.** With his bar empty his defense counts as 0 and no kit heals him. The cast costs him the
seconds without his shield, half his health, and leaves him the kits again. `RaceStamina.Walk` walks the fight without the
spell. Only where he falls that way does the guard call for it (`SecondWind.Call`), in a hunt and on a walk alike: with the
fewest casts that let him live to the last kill. Where none do, and his health does not pay for the way home either, it is
called for with those that bring him nearest to that kill. `FieldStamina` then begins it as his stamina is spent: one cast,
of the level that gives the most stamina for each second of open hands, no kit in the move. Where he lives through the
last kills on an empty bar he swings on, which is quicker and safer.

The fights played for this choice are in [session-log.md](session-log.md), "The swordsman's heals". By them the cast pays
against one at level 20 and against two at 30 and 40; elsewhere he swings on or goes home.

**The way home is the /lifestone command** (`CharacterRole.HomeByCommand`, `RecallHome`), for a retreat, a trip and the end
of a hunt alike. By `Player_Location.cs` `HandleActionTeleToLifestone`:

- it plays a motion of 15.06 seconds and he can do nothing else in it, no kit, no drink and no swing;
- it puts him in peace mode first. There his shield stops nothing and his weapon's share of his Melee Defense is gone
  (`Creature_Combat.cs` `GetShieldMod`, `WorldObject_Weapon.cs` `GetWeaponMeleeDefenseModifier`);
- a hit does not end it. More than 8 m from where he began, the server answers that he moved too far, and he sends it once
  more;
- it takes half his mana, and nothing he does in the field needs that;
- it is refused while he is busy, after a fight with a player, where recalls are off, and when he is tied to no lifestone.

So with creatures on him nothing costs him more than leaving. What one of them takes a second, by the simulator
(`fight-sim matchup`, the third column with `--peace`):

| Level, buffs | Creature | As he fights | In peace mode | Largest hit there |
|---|---|---|---|---|
| 12, the bot's | Tusker Crimsonback (1627) | 0.22 | 0.64 | 10 |
| 30, his own | Tusker Redeemer (22520) | 0.59 | 3.69 | 64 |
| 35, the bot's | Tusker Redeemer (22520) | 0.01 | 0.25 | 13 |
| 35, the bot's | Olthoi Swarm Worker (24306) | 0.46 | 2.74 | 15 |

**When he leaves a fight** is one answer for all who may send him home: a hunt, a walk, the guard, the keeper and the
survival layer (`LosingRace.Decide`).

- **He stays in every fight he lives through** on average, with a largest hit to spare. The uses left in his kits, his
  drinks and his stamina are counted, and the creatures as they fall. With 28 health at level 14 one Tusker Crimsonback
  takes 1.2 of it and two take 3.4, and he dies in none of 2,000 fights (`fight-sim packs`).
- **From one he does not live through he goes while his health still pays for the motion.** Its price is what the
  creatures on him take in peace mode over its seconds, and a largest hit (`RecallWayOut.Takes`). He goes a little above
  that: at what the motion takes with no stamina left, with the seconds of one more heal before it and a second largest
  hit (`RecallWayOut.GoesHomeAt`). At a lower line one hit, or the last of his stamina, puts him under the price. All
  that are on him now are in the price, also those about to fall.
- **The next to fall goes first.** When the swings he still has time for fell one of them, and the fight with the rest
  does not read lost, he stays for that kill and asks again: with fewer on him the motion takes less.
- **Under the price he fights on** and heals, and the log and the panel say so.

A group is judged by a harder question before he goes to it ("How many at once", above; `LosingRace.Forecast`). A travel leg
that must turn back under the price walks back to where it began (`TravelLeg.Retreat`), and a quest's way out of its dungeon
is the walk (`QuestRun`).

What the dead took is no loss that goes on: with none left alive on him he rests where he won
(`LosingRaceInput.LossIsOver`), whatever his health is. Who is on him the fight knows: it holds each blow to the creature that
struck it, where the server names the kind alone. Where no fight of the hunt runs, as on a way home, the server's motions
tell it: a creature is after him when its last motion moves to him, turns to him or strikes at him. So another of the kind
that stands near and has done nothing to him is not counted, until an attack comes again
(`AutopilotVitalsGuard.NobodyOnHim`). An attack that misses him counts as one (`HostileWatch.AttackingWithin`): he evades most
of what strikes at him as he fights, and far less of it in peace mode.

The guard reads the race over his heal line too, because the price can lie above it: five Crimsonbacks take 58 of his 61
health at level 12, and he heals at 37. Over the line it counts the kit or the drink he holds at what it gives him on the
line, where he will use it: a kit gives a whole man nothing. A trip waits for its lull as a mage's does.

**Before a way home he counts all that are after him** (`AutopilotVitalsGuard.RaceWithRunners`). One that runs at him and has
not struck yet counts as if it were on him, because it reaches him long before the 15.06 seconds are over. He is asked where
the command is sent (`RecallHome`), so the way home after a failed station and the one at the end of a run have it too:

- **Does his health last the motion** (`JourneyFacts.WayHomeShort`)? If not, nothing is sent.
- **Does he live through the fight** (`JourneyFacts.FightsFirst`)? Then he fights first and goes with nobody left on him. A
  retreat does not ask this: the leave was decided a moment before.

Held back, he fights where he stands, then goes (`TravelLeg.RunHome`). He breaks that fight off when it turns: he would
not live through the rest of it, and his health still lasts the command. He sends it whatever his health is when no
attacker was in reach for the command's own 15.06 seconds, and after a fight-back that killed nothing. The log and the
panel say which. A leg of a journey that turns back asks both questions too (`TravelLegSafety`). A trip's recall and a
quest's way out of its dungeon have no fight-back of their own and ask the first alone.

The last resort (`LastResortRule`) sends the command without a question of its own: his one way home is the command, so it
begins only after a way home that asked and failed, or from the guard, which asks first.

**After a death** he heals with what he kept and goes to the buff bot before any fight, when the bot's stop is on. Without
the bot he goes on as a mage does.

**What his blows take** is read by one rule (`BlowLog`). The server names the creature he hit and not its id. It was the one
the server holds for him, when the name fits. The fight, the guard and the kill rate all read it there. The killing
blow sends no damage, so it measures nothing. The seconds between two blows are a swing's only on one creature: the way to
the next is not counted (`KillRate`).

## What he carries

**His supply lines come from his ground and his role together,** in the one place that makes a character's lines
(`LogisticsCounters`): the ground's first, then the role's (`CharacterRole.Remedies`, `RemedyLines`), which are healing
kits, stamina drinks and health drinks. A war mage's role has none, so hers are her ground's alone. Of the ground's lines he
keeps what the casts he makes burn: the components of his own buffs, from the burn plan (`ComponentNeeds`), and nothing for a
bolt or for his mana. What the coin is saved for, the stops in other towns, the sale and the drops ask the same lines
(`SupplyLines`). So the Platinum Scarab is the buff bot's fee to him and nothing else, from level 60 on, by the counts she
stocks it in ([autopilot-rules.md](autopilot-rules.md)).

**Which kit and which drink** (`RemedyPick`). The healer of his ground's home town sells several (`healers.json`). He buys
the one that gives back the most a second by the rules his fight heals by, its chance counted, at the health he heals at
(`FightEmergency.LineFor`). A kit's chance falls with the health he misses, so its boost weighs more there than at full
health: with a Healing of 160 and 171 health the Gifted kit gives 23.6 a second and the Peerless kit 23.3. Only a ware counts
that the trip's money pays clear of the trip line. While it pays none, he buys the one that costs the least for what it
gives. In Holtburg that is the Handy kit, and the Adept kit once a trip may spend 204 pyreals. The log says the choice and its
reason whenever it changes. He takes kits and drinks off a corpse whatever they are worth, until he holds what a sale would
leave him (`RemedyLines.Wants`). They count as much as bought ones, and his fight takes the best first, wherever it is from.

**How many.** As many as last to the next trip that is due anyway (`PackBudgetRule.SupplyMinutes`, 75 minutes). Each visit
measures what the hunt used (`PackRoomMemory`), a kit by its uses, and on a new ground the last one's use counts until a
visit has measured the new one. Until then, and however little it measures, his stock lasts a model's hour
(`TODO(fighter-supply-floor)`): kits for 23 times his full health, stamina drinks for twice his full stamina, and behind the
kits the health drinks that fill him twice from the line he heals at. The first two are `tools\fight-sim.ps1 matchup 1627` at
level 12 under the bot's round, with 61 health and 82 stamina. Three Tusker Crimsonbacks at a time take 9.0 health in 19.0
seconds and one takes 4.6 stamina of his swings in 5.6, while 0.32 health and 3.23 stamina come back every 5 seconds. The
hour is of fight after fight, so the 1.07 seconds the report gives from a kill to his next swing are added to each time. An
attack on him takes a point of stamina besides, and his rests give that back. At that level it comes to 4 Adept kits,
4 Stamina Tinctures and 2 Potions of Healing. His settings file can name each count
(`healing_kits_to_carry`, `stamina_drinks_to_carry`, `health_drinks_to_carry`), and 0 is none.

**When he goes for more.** The kits call the trip, with less than half a kit's uses left, and so do the stamina drinks with
none left: at no stamina a kit heals nothing. The health drinks call one only when his file says no kits. With no kit and no
health drink left the line is under its stop, as a mage's is without tapers, unless his hunts on this ground never asked for a
heal; no stamina drink left never presses. A trip that cannot pay what called it clear of the trip line is not made, and the
drinks count on what the kits he lacks leave (`LogisticsCounters.IsHeldBack`). What pays is his coin and what his buyers give for the loot he carries: the
ground's share of the two (`trip_spend_percent`), and all of both when nothing is left that heals him. The first audit of a
session fills his stock up before he goes out, when the money pays one kit or one drink at least.

**In a visit what heals him comes first.** The money goes to his kits and his drinks, up to their counts, before a focus and a
scroll. Those two get only what pays no more of them. When he has loot to sell, the healer's stop comes after the stops that
buy it, and what the healer himself buys, his spare kits among it, goes at the same stop. The ware is chosen again by the coin
held then (`ResupplyRun.RemediesNow`), since a sale can bring more than the plan counted on, or less.

**A sale leaves him the stock of two trips** (`RemedyLines.TripsKept`), since a kit sold today and bought again at the next
trip costs him both of the healer's rates. Of what is over, the kit that heals him worst goes first, and of two alike the
emptier. His weapon, his shield, his wand and his foci stay by the rules for his hands and for components
([pack-rules.md](pack-rules.md)).

**His load** with the gear of his chest ("His first armour") and a full stock, against his capacity:

| Level | Load | Of his capacity under the bot's round | Under his own buffs |
|---|---|---|---|
| 5 | 8,662 | 40% of 21,600 | 49% of 17,850 |
| 10 | 8,712 | 37% of 23,250 | 45% of 19,500 |
| 20 | 8,842 | 31% of 28,200 | 36% of 24,450 |
| 40 | 9,072 | 26% of 34,950 | 29% of 31,200 |

The Tusker Cave, the Tusker Abode and the Tusker Barracks send him home for his load at 150% of his capacity
(`burden_trip_percent`), and in the Abode the hour holds it to what his jump there still clears. The grounds before them go
by their own loot line (`loot.load_line_percent`), as they do for a mage: the Redoubt and the outskirts 125%, the Lodge
110%. What is left under the line is room for loot.

**A school's focus** is bought once the school is trained and the purse pays it (`FociPlan`): the Foci of Verdancy with Life
Magic, the Foci of Enchantment with Creature Enchantment. The scriveners sell one for 25,000 pyreals (its value of 500 at
their rate of 50, SELECT of `weenie_properties_int` type 19 and `weenie_properties_float` type 38).

## What his hands hold

One rule says what a climber's hands hold while nothing is cast (`RoleHands`), and one routine puts it there and checks it
(`HandsRun`). For a war mage it is her caster. For him it is a sword, or his own dirk until a sword serves him better,
and the best shield. The start audit, a recovery, a death, the worn restore and a town trip all run it.

- **The hands are emptied first, in peace.** The server refuses a caster beside a weapon or a shield, and takes no piece
  off by itself (`Player_Inventory.cs` `CheckWeaponCollision`).
- **He is a swordsman.** A sword or the dirk his Academy made goes before every other weapon of his skill, however hard
  that hits. An axe or a fist weapon is for the day he holds neither. A weapon the server names no kind for goes by its
  name: the world's data gives the Atlan Swords none, nor the Isparian staves (SELECT `weenie_properties_int` type 353).
- **Among those the weapon** is the one that fells the creatures of his ground fastest, on average over the kinds he
  hunts there (`WeaponWorth`). The rating's own sheet gives the seconds, with his best swing at each ("Where he
  climbs"): the weapon's element against their armour, how often he hits, the strikes in a swing, his shield in the
  other hand. What the weapon casts in his hand counts too, while it has mana and he may light it: the auras (Blood
  Drinker, Heart Seeker, Swift Killer, Defender), the cantrips and a line on an attribute (`SwingItemSpells`,
  `OutfitSheet.AddOwn`). A looted one asks a Heavy Weapons skill for that (`TryMutate_ItemSkillLimit`). Of an aura and
  the bot's of the same kind the stronger stands. What the weapon in his hand casts leaves the hand with it, so it
  counts for no other (`WeaponWorth.Wielding`).
- **The ground is stated from the first step of a run** and by each town trip's gear phase, so the first trip after a
  start chooses by it too. Seven outdoor grounds of the catalog name no creatures, Holtburg's outskirts among them.
  There the mean hit times the swing speed decides (`WeaponJudge`), and no sword is sold on that word. A hit is drawn
  evenly between the least and the most (`DamageEvent.cs`). The speed is 1 / (1 - Quickness / 300 + weapon time / 150),
  held between 0.5 and 2 (`Creature.GetAnimSpeed`).
- **A better sword on a corpse is his, whatever it sells for** (`RoleHands.JudgeFound`; `found_weapons` in the settings
  file, on). He has the server read each one-handed melee weapon there. He takes a sword of his skill that he may wield now
  and that fells his creatures faster than the sword or the dirk he holds. While he holds neither, he takes the first he may
  wield, however slow: he is a swordsman, and the next better one takes its place. The hunt and a quest's kills ask the
  same rule. A better shield is taken the same way.
- **One sword for later stays in the pack** (`RoleHands.ForLater`): one he may not wield yet, whose level or raw weapon
  skill he reaches within ten levels, and that beats the sword or the dirk he holds. The skill ten levels on is worked out from the share
  of his experience the skill and its attributes had so far (`WeaponWorth.PointsAhead`). Of two such swords the better one
  stays and the other is sold.
- **The sword an errand's hunt needs stays too** (`RoleHands.ForHunts`): of those he may wield, the one that fells the
  creature with the hunt's item soonest. It is taken off a corpse for that, and kept, while an errand of his level, or of a
  level still ahead of him, that he runs by himself still hunts, however little it does on the ground he is on.
- **It goes into his hand between two fights,** on a hunt and on a quest's walk alike (`WeaponExchange`): at the corpse he
  took it from or at the next one, and before a quest's next fight, but only with nothing attacking him. Who comes
  meanwhile waits until the hand is filled, for in the middle of the exchange he would fight with bare hands. Each piece is
  tried once, so a sword that an exchange could not put in the hand hides no better shield. What a step of the quest gives
  him for his hands goes there at once ([session.md](session.md) section 58).
- **On a new ground the hands are judged before the first stance** (`FightScenario.HandsForTheGround`), unless he is attacked
  already. And at the first swing at a creature that nothing in his hand hurts he takes from his pack the weapon that fells it
  soonest, with the creature on him, for no quiet comes while it lives (`RoleHands.InPackAgainst`, `WeaponExchange`). The
  hunt, an errand's hunt and a fight on the way ask the same rule. One that nothing he holds hurts is set aside until he
  holds another weapon. `found_weapons = off` stops these exchanges too.
- **One exchange never undoes itself.** A weapon it put on that reads worse in the hand than in the pack goes back once
  and is out of that exchange.
- **The shield** is the one that lets the least of a blow through on his ground (`WeaponWorth.Passes`), then the one that
  casts more on him, then the lighter one. ACE counts no more of a shield's level than his Shield skill, half of it while
  the skill is trained and not specialised, and nothing of a blow from behind him (`Creature.GetShieldMod`).
- **A piece that is not read is not judged.** The log names it (`TODO(hands-unread-item)`). A piece the server refuses is
  passed over by name and the next best goes on. A pinned piece in the hand stays there.
- **What his hands need is never sold, dropped or salvaged** (`RoleHands.Keeps`, the pack rule `gear-hands-kept`): the
  best weapon and the best shield he may wield, the sword for later, the one for an errand's hunt, any piece not judged
  yet, and always his own dirk. It is bonded, so no death takes it, and it is what he fights with when a sword is gone. A
  refused wield, an unanswered appraisal, a pinned piece in the way or a full pack leaves his hands empty, and the next
  try finds both still in his pack. One free slot is enough to change both hands.
- **What his hands do not need is loot, whatever it casts** (`RoleHands.Judges`). The wear judges and the keep of great
  pieces have no say in a weapon or a shield, so a shield with a Major is sold when a better one is on his arm, and a
  worse one stays on its corpse.
- **A hand left empty is filled again** (`RoleHands.Missing`). Before each station the run asks whether a hand of his
  lacks a weapon or a shield that lies in his pack, and puts it there first. What the server refuses is tried again
  after 30 s, three times in a row at most, then before the next station. A fight does not begin while his weapon lies
  in his pack: it fails by name, the recovery puts it in his hand once, and a weapon refused then ends the run by the
  recovery's own rule. A shield that stays refused stops nothing, and he fights without it.
- **A looted wand never goes to his hands** (`SelfEquipJudge.WearsCasters`). The best caster in his pack is the one his
  own buffs take, and it goes back to the pack after them.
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

**A trip without a wand goes on.** When he holds none and the purse does not pay for one, he sells first, and the sale pays for
his kits and drinks and then for the wand (`ResupplyStation.PlanFloor`). A mage's trip ends there: she cannot fight without one.

**One wand stays in the pack** (`CharacterRole.CastersWanted`), for his own buffs ("His own buffs") and for the spell that
turns his health into stamina ("His stamina"). He casts nothing as he stands in the field (`CharacterRole.CastsInTheField`),
so no trip is made for tapers, scarabs, mana potions or a scroll. A visit made for another reason buys the scrolls, and the
tapers and scarabs his own casts burn until the next planned one (`BurnPlan`). The Platinum Scarab the bot asks for from
level 60 is stocked as a mage's is.

One more thing asks for a caster in the hand and fails by name for him: lighting a piece of gear (`GearActivation`). He
learns no recall (`ScrivenerLearnPlan.LinesFor`): one in the book would be tried on every way home. So a quest with a recall
by spell is none of his ("His goals").

## His own buffs

He casts what the buff bot's round does not hold: the armour lines, on what he wears and on the shield. With no round he
casts every line his skills allow. The pass is the buff cycle's (`BuffCycle`), as a mage's is, and so is the level of each
line. His own are what begins a pass, what the mana goes to (`BuffCycle.FromThePool.cs`), the way to the wand and back, and
the shield.

**The order.** A caster cannot be in the hand beside a weapon or a shield (`Player_Inventory.cs` `CheckWeaponCollision`), so
`CasterSwap` frames the cycle for every caller of it: at home, in the ground, after a death and on a trip.

1. The run of swings ends, then peace, the shield to the pack, the weapon to the pack, the wand in the hand, the magic mode.
2. The lines his mana pays for, the most useful first. An armour line is one cast at himself, for what he wears, and
   another at the shield in the pack.
3. Peace, the wand to the pack, the weapon in the hand, the shield on the arm. The fighting stance waits for a fight.

The swap begins at the first line that is really cast, so a pass with nothing to cast moves nothing. It asks for two free
slots in his packs and says so by name when they are not there: the server takes a piece off before it looks for the room
(`Player_Inventory.cs` `DoHandleActionPutItemInContainer`).

**The shield in the pack.** An armour line cast at himself reaches what he wears and nothing else (`WorldObject_Magic.cs`
`TryCastItemEnchantment_WithRedirects`), and the shield is off his arm by then. A shield in his own pack is a target the
server takes (`Player_Magic.cs` `GetTargetCategory`, `VerifyNonComponentTargetType`). Such a cast costs the line's bare
mana, with nothing added for the pieces he wears. Its time runs in the pack as on the arm (`Container_Tick.cs`), and the
ledger counts it by the shield's own id (`ArmourBuffLedger`).

**When a pass begins.** Every caller asks one question first (`PassPays`): at home after the bot's round, on a trip, in the
hunt between two fights, after a death. A wand is held and his packs have room for what comes off, a line is due, and the
mana is full or pays for every due line that takes something off a blow or comes right after those ("The most useful line
first", below); for every due line where none of these is due. One of these lines that stood this session and has run out
waits for its own price alone: he fights without it until it is cast. With no wand or no room he goes on without the lines, and the log and the panel say
why, and no fight is stopped for a pass that could not begin. A pass casts what the mana at hand pays for, what has run out
of these lines first, and ends: when the 40 mana of a line on what he
wears are not there, the 20 of one at the shield may be. It turns no stamina into mana, drinks nothing and rests for
nothing: his stamina is for the fight ("What his experience buys"). The lines left over wait. The pool fills while he
fights, and his weapon is not put away for a line that still stands or was never cast while it does.

**What is due.** A line is due while a piece it lands on would gain by it: the piece carries less than the level he would
cast, or loses it within 300 s. What it carries is the stronger of an earlier cast and its own spell, for of one family the
server counts the strongest (`PropertiesEnchantmentRegistryExtensions.cs` `GetEnchantmentsTopLayer`). A cast at himself
lands on all he wears. The five pieces of his first armour carry Impenetrability II, so at level II that line is due only for
the shirt and the breeches under them, which are a layer of armour too (`Monster_Melee.cs` `GetArmorLayers`). A piece's own
spell counts while the server has it on the piece: it goes with the last of the piece's mana (`Player_Tick.cs`
`HandleManaDepleted`), and it never comes on for a wearer who does not meet what it asks (`Player_Inventory.cs`
`TryActivateSpells`). The shield is asked for itself, since a cast at himself does not reach it.

**The most useful line first** (`BlowFactor`). A line is worth the share it takes off a blow of the creatures of his ground,
the mean over the damage types they deal. The blow meets the armour of the pieces, the shield, and his resistance. Of the
shield the server counts no more than his Shield skill, and half of it while the skill is only trained
(`Creature_Combat.cs` `GetShieldMod`). A line that takes nothing off a blow is not due: a bane against damage nothing on his
ground deals, or more armour on a shield that is over that cap. The mastery of his weapon is weighed with them: more of his
strikes land by it, a kill takes less time, and it is worth the blows of the time it saves (`BuffCycle.OnAKill`). Where nearly
every strike lands that is near nothing. Rejuvenation changes no blow and comes next, before what still stands is renewed,
since it cuts his rests short (`BuffProfiles.SwordsmanFirst`). So does the mastery while his weapon or his ground is not known. The rest come last, and of them Focus and Willpower, which serve his casts alone. The log names the due lines as a pass begins, each with its price and its worth.

**Where it runs.** Only where nothing can reach him: no creature that can attack within 24 m, no attack heard for 10 s, and
no target held by the server (`SwapQuiet`). A mage's fight refreshes her lines between two kills. His stops for the pass once
it is quiet, and until then the panel says why the buffs wait. A creature that comes before the fight is at its safe point
takes the stop back, and he fights it (`IStoppableFight.WithdrawStop`). A rest before a pull goes to its end first, since the
fight after the pass would not take it up again. The pass goes before the keeper's heal, which without a kit is minutes of
rest, and that follows it. What attacks in the middle ends the pass: he takes weapon and shield back and fights, and the rest
is cast later. That fight goes on as the hunt when at its lull something can still reach him.

**In an errand's hunt** the same rule begins the pass (`AutopilotScenario.LinesDue`). The quest's station stands still for it
where he is and fights on after it (`IStationSubFight.PauseFight`). The bot's round lasts an hour, and a hunt for motes
ten. So the errand's fight is left for a new round when the ground's would be, and the errand is called again after the trip
(`SubFightRoundDue`). While the latest stop at the bot failed and a line of its round is due, an errand with a fight still to
come waits at home, and the panel says for what (`ErrandWaitsForRound`).

**A swap that was cut** leaves nothing wrong. When the pass is gone with the wand still in his hand (a watchdog, a retreat or
an order ended it), or the server refused a piece on the way back, weapon and shield come back before anything else runs
(`AutopilotScenario.OwnPass.cs` `HandsComeBack`). After a crash, a sign-out, a stop or a death the start audit, the worn
restore and the death's own steps do it. All of them run `HandsRun`, which empties the hand of the wand and fills both hands
("What his hands hold"). The memory of the worn set takes nothing while a swap is open, so the wand is never remembered as
his gear.

**What the server refuses waits,** so his fight is not stopped for the same refusal again. A swap it refuses, or a cast it
does not answer, ends the pass and not the run, and every line still due is held back for 900 s (`buff_pass_wait_seconds`).
When it answers a cast and casts nothing (an error, or no enchantment named), the pass goes on and that line alone is held
back as long. A fizzle holds nothing back, nor do a wand or room he lacks: his lines are due as soon as he has them.

**The cost,** over an hour, two lives of a line (1,800 s), from full mana, with his first armour over his clothes and the
Round Shield, in the ground of his level, whose creatures bludgeon (`SwordsmanOwnBuffsTests` prints it). The armour casts
its own spells on him, 15 points on each of his six attributes ("His first armour"); under the round its stronger ones
count instead. Each cast takes the server's own seconds and none fizzles. Mana comes back at its base rate of 1 in 5 s,
whatever his stance (`Creature_Vitals.cs` `GetStanceMod`). A blow is the share of its damage
that armour, shield and resistance let through (`BlowFactor`), as he stands before the first pass and as the mean over the
hour.

| Level | Passes | Casts | Seconds in all | The longest | A blow, before and over the hour | On himself, with its share of the hour | At the shield |
|---|---|---|---|---|---|---|---|
| 5 | 9 | 9 | 30 | 5 | 3.7%, 2.1% | Impenetrability II 91%, Bludgeon Bane II 97% | Impenetrability II 100% |
| 5, with no round | 0 | 0 | 0 | | 20.7% | none | none |
| 18 | 9 | 9 | 34 | 6 | 3.7%, 1.5% | Impenetrability III 86%, Bludgeon Bane III 96% | Impenetrability III 100% |
| 18, with no round | 3 | 6 | 18 | 7 | 20.7%, 12.1% | none | Impenetrability II 100%, Bludgeon Bane II 100% |
| 32 | 8 | 8 | 34 | 6 | 3.7%, 1.1% | Impenetrability IV 83%, Bludgeon Bane IV 94% | Impenetrability IV 100% |
| 32, with no round | 8 | 11 | 39 | 8 | 18.4%, 5.6% | Impenetrability III 83%, Bludgeon Bane III 91% | Impenetrability III 100%, Bludgeon Bane III 100% |

- **He keeps all of his stamina:** 55, 112 and 189 at the three levels under the round, at the end of the hour as at its
  beginning, with none coming back.
- **What stands for nothing has its reason in the log.** At level 5 with no round his Item Enchantment is 54, and no level of
  a line reaches the chance of 0.75 a cast is held to. At 18 with no round an armour line on himself costs up to 48 mana at
  level II and his maximum is 47. Bludgeon Bane at the shield takes nothing off a blow while Impenetrability has the shield
  at the cap his skill sets.
- **The shield's line is worth the most,** because the shield's share multiplies the armour's. The simulator says the
  same of a stronger shield: with 60 armour on it in place of 20, five Tusker Redeemers (22520) at level 20 take 38 and
  42 health from him in two runs, in place of 55 (`fight-sim matchup 22520 --build-buffs bot`, in his plate with the
  Academy Dirk, the Tower Shield 95 for the Round Shield 93).
- **A swap both ways** is six moves of the hands. The seconds above hold 0.8 s for it, which is the scripted server's; the
  live server's is in the log line that ends a pass (`swap_s=`).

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

**A piece of the plate goes when a better one is worn in its place** ("What he wears"). The leather set a mage's town trip
can buy is not for him (`CharacterRole.BuysLeatherSet`).

## What he wears

**One judge answers for every caller:** what a piece changes in the experience an hour of his own fight on his ground
([rating.md](rating.md#equipment-points), `OutfitScore`). The loot in the field, the gear phase of a trip, the outfit search,
the gear keep and the sale all ask it. Armour, Melee Defense, his weapon skill, health and stamina count by what they change
there. He has no points for anything his fight does not feel, as a mage has for her lines.

- **The field judges at a glance, the trip in full.** The loot and the gear phase score a piece against the pack of the
  ground's best spot (`OutfitScore.Fast`). The search and the keep score the whole hour on the ground's map
  (`OutfitScore.Exact`), and the keep asks the next two grounds of his ladder too. So a piece he took can lose at the
  trip: where the creatures that come back bound the hour, a shorter fight adds nothing to it. So his file has
  `outfit_armour = on`: of two sets with the same hour, the one that costs him at least 5% less health a fight wins
  (`OutfitHealthTie`; [autopilot-rules.md](autopilot-rules.md), "Out of the robe"). With it off he takes the hauberk below
  on Tusker Abode at level 20 and carries it for Tusker Barracks, and in the Barracks at level 60 he takes it and sells it.
- **What the bot's round and his own buffs hold already is worth nothing on a piece.** The registry is worked out for each
  outfit: the bot's round while it covers him, then every line of his own that this outfit lets him cast, then the piece's
  spells (`GearBuffs.Regrow`). So the plate's five lines on his attributes cost him nothing under the round. Without it they count
  while his own are weaker, and the helm's Focus and Self count by the lines they let him cast.
- **A line only a caster uses is worth nothing to him,** and a free finger or wrist takes only a piece that gains
  (`OutfitTerms.FillsOnGain`).
- **A defence skill a piece asks for** is judged like any requirement when his role trains it, Melee Defense
  (`KeepAsideRule.DefenceSkillNeeded`). A piece that asks for Magic or Missile Defense stays out.
- **The plate is no pin.** The search tries every set that covers what he covers now, so no part is left bare. A piece that covers
  only a part of what his hauberk does is taken in the field, and worn on the trip that has others for the rest.
- **He has no store, so no spare rides along.** The keep holds a great piece that alone gives as much as the whole one it would
  replace, and waits for a piece that covers the rest, two for each place at most (`GearSpareTerms.Carried`). This rule
  acts whatever `gear_spares` says: a report run would keep every great piece in his pack.
- **The plate he took off goes back to Pathwarden Thorolf** on the trip (`GearReturn`), once something worn covers its
  parts and the keep does not hold it. ACE lets nobody drop or sell it, and the hauberk alone weighs 2,500.
- **The sale waits only for a search that was made.** A piece of loot is kept as not weighed yet only when the search ran at
  this visit (`GearKeepMemory.SearchStands`). With none he keeps what he wears and sells the rest, but for a great piece of
  use to him, which waits for a visit that can weigh it.

`ResupplyStationTests.Each_caller_judges_a_found_piece_by_his_fight` holds the verdicts on thirteen pieces of the
server's own at levels 10, 20, 30, 40 and 60, and `Found_gear_on_a_grounds_own_map_is_worn_or_carried_or_sold` those of
seven on his grounds' own maps. These are the model's gains for some of them, in percent of the experience an hour under
the bot's round, against one creature of his ground at a time (`OutfitScore.Lone`), on his sheets from the simulator:

| Piece, in place of | 10 | 20 | 30 | 40 | 60 |
|---|---|---|---|---|---|
| Chainmail Hauberk, armour level 256, the plate's | 6.1 | 8.8 | 3.6 | 7.9 | 2.4 |
| Platemail Gauntlets, 304, the plate's | 1.0 | 1.4 | 0.6 | 1.3 | 0.4 |
| Studded Leather Boots, 181, the sollerets | 0.08 | 0.46 | 0.20 | 0.16 | 0.05 |
| a ring with an Epic Coordination and an Epic Focus, no ring | 9.8 | 25.6 | 10.3 | 20.3 | 6.3 |
| a bangle with five lines of mana, no bangle | 0 | 0 | 0 | 0 | 0 |

A swap asks a gain of more than 0.1 (`wear_score.swap_margin` of `fighter.json`), so the boots are worn at levels 20, 30 and
40 alone.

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

The simulator chose them: `tools\fight-sim.ps1 rank`, on Hazzard grown to each level with the bot's round and his plate,
at 20 with the Academy Dirk and the Round Shield and from 30 with the Sword of Lost Light and the Superior Shield. Each
cell is the experience an hour of swinging alone, with no walk and no rest, and how often the ground's usual pack kills
him with no heal counted.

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

Each rung's `move_on` figures, and the level each was taken at, are in the rung's own source line (`sources.move_on` in the
file). The floor of a rung is half the kills an hour he makes on its ground, with his walks, his looting and his rests in
them. The simulator's rank has none of those. The figures are for the Academy Dirk and the Round Shield he starts with, by
the rule in the file (`sources.move_on_rule`).

**His kills an hour live,** his walks, his looting and his rests in them, beside the rating's round on the figures he
had as each stretch began (`climb/step3-levelup.log` of the run). He was under the lines of his own pass alone, but in
`h13-a`, where another's round stood on him. `d06-b` is a double of him.

| Ground, run | Level, in his hands | Kills | An hour | The rating |
|---|---|---|---|---|
| the Redoubt, `d06-b` | 6 to 9, the Academy Dirk | 38 in 733 s | 187 | 210 on his sheet at 8 |
| Tusker Lodge, `h14-own` | 26 to 30, the Flaming Cestus | 951 in 9,937 s | 344, 1.26 M | 322, 1.17 M |
| Tusker Cave, `h16-own` | 30 to 32, the Flaming Cestus | 227 in 2,678 s | 305, 1.59 M | 310, 1.61 M |
| Tusker Cave, `h19-own` | 32 to 34, the Flaming Cestus | 536 in 6,273 s | 308, 1.60 M | 318, 1.66 M |
| Tusker Abode, `h13-a` | 20 to 25, the Flaming Cestus | 111 in 1,743 s | 229, 4.18 M | 205, 3.73 M on his sheet at 22; 229, 4.17 M at 25 |
| Tusker Abode, `h18-own` | 32, the Flaming Cestus | 15 in 632 s, and he died | 85, 1.57 M | 10, 0.18 M |
| Tusker Abode, `h21-own` | 36 and 37, the Flaming Cestus | 39 in 1,223 s, and he fell back | 115, 2.10 M | 10, 0.18 M |
| Tusker Abode, `h23-own` | 38 and 39, the Flaming Ken | 45 in 1,387 s, and he fell back | 117, 2.13 M | 30, 0.55 M |

- **His pace was measured in the Lodge's hour and the two of the Cave.** So those three test the map's walks and his
  rests, and not how long he stands. The Abode's hours had no part in it.
- **In the last three he made more of the Abode than he is promised there.** The rating counts the creatures whose pull
  he survives, and no others. He took larger pulls: 7 of the 13 of `h18-own` were of more than the three he survives,
  and 7 of the 49 of `h23-own` of more than the four. One of the three hours ended in his death, and two in a retreat.
- **They paid him no more than the Cave.** With the way, his stops and the death in them, the three cycles gave 105
  kills in 4,630 s, 1.49 M an hour. The cycles in the Cave gave 1.56 M in `h16-own`, 1.57 M in `h19-own`, 1.59 M in
  `h20-own` and 1.53 M in `h21-own`.
- **One stretch stands in no row.** In `h22-own` he made 142 kills in 2,477 s of the Cave, 206 an hour, and struck with
  five weapons in the run, so no one sheet is his for it.
- **The Redoubt is rated too high.** The rating has one standing for every ground, 2.85 s a kill. A kill of `d06-b` took
  19.3 s: 5.5 of swinging, 4.9 at its corpse and 8.9 of walks and waits. The rating has 17.1: 5.6 of swinging, his 2.85 and
  8.7 of walks and rests.
- **It is his looting that is missing there.** With hands that kill at one blow he made 227 kills an hour of the Redoubt from
  level 8 to 10 (`h06-a`) and 215 from 13 to 15 (`h09-a`). The rating has 270 and 280, and 206 and 210 with the 7.7 and 8.0 s he
  stood a kill (`At_the_Redoubt_it_is_his_standing_that_is_missing`). His `[Loot]` line keeps 1.6 to 1.7 pieces of a corpse
  there and 0.3 to 0.4 in the Lodge and the Cave, at 2.1 to 3.1 s a piece (`TODO(dungeon-fit-pace-derived)`).

**The ground he hunts is the live rating's pick,** as a mage's is ([rating.md](rating.md), section 11, and section 16 for
his figures). He leaves his ladder's ground for one that pays a fifth more, at his next departure from town. These are the
picks over the whole catalogue: the experience and the kills an hour, with his walks, his looting, his rests and the way in
(`SwordsmanPickDatTests`). He is in his first plate, with the bot's round on him and a Handy Healing Kit of 18 uses in the pack. The
dirk is the Academy Dirk with the Round Shield, the sword the Sword of Lost Light with the Superior Shield. Under 20 the
sword is not worked out.

| Level | In his hands | His ladder's ground | The rating's best |
|---|---|---|---|
| 5 | the dirk | the Redoubt: 295,000, 299 | the same |
| 6 | the dirk | the Redoubt: 296,000, 300 | the same |
| 10 | the dirk | the Lodge: 1.05 M, 312 | the same |
| 12 | the dirk | the Cave: 1.07 M, 220 | the Lodge: 1.08 M, 319. That is no fifth more, so he stays |
| 20 | the dirk | the Abode: 175,000, 10 | the Cave: 1.65 M, 330 |
| 20 | the sword | the Abode: 3.27 M, 187 | the same |
| 30 | the dirk | the Abode: 3.73 M, 213 | the same |
| 30 | the sword | the Abode: 4.56 M, 260 | Tusker Quarters: 5.06 M, 168. That is no fifth more, so he stays |
| 40 | the dirk | the Barracks: 1.80 M, 60 | Tusker Quarters: 5.06 M, 168 |
| 40 | the sword | the Barracks: 1.80 M, 60 | the Sho Black Spawn Den: 6.79 M, 224 |
| 60 | the dirk | the Barracks: 1.80 M, 60 | Crystalline Crag: 12.27 M, 113, by the outdoor estimate, which knows no packs |
| 60 | the sword | the Barracks: 5.71 M, 190 | Crystalline Crag: 16.28 M, 151, by the same estimate |

- **These are the kills of pulls he survives,** and no others. At 20 the dirk survives no pull of more than three in the
  Abode, and the best of it for him is one place with ten kills an hour. In the Barracks he survives six together with
  the dirk at 40 and nine with the sword, and the pulls there are of 3 to 19.
- **The sword and its shield open the Abode at 20.** The sheets hold no line of his own pass. His own Impenetrability II
  on the Round Shield (50 armour on its 20) makes 30 kills an hour of the dirk's 10.
- **His first settings file keeps him to his ladder's grounds.** Its `[Grounds]` gives the rating the ladder's ground of
  each level, its alternate and the grounds of his lower levels, and every other ground by order only. The first line of a
  level is its main ground, so a lower ground stands below those of the later levels.
- **With no buff bot he takes a ground of his lower levels.** His own lines alone do not keep him alive on his ladder's
  ground of the level, as the table below has it. When none is safe he waits in town, and after each wait the bot and his
  own pass are asked again ([rating.md](rating.md), section 11, "The start pick").
- **Without his shield** he picks the same, but for the Cave in place of the Abode at 20 with the sword. Where the
  others of a pack stand is not known, so the shield is read as in front of all of them.
- **A creature that may hold armour or a shield** has no figure for the pick ([rating.md](rating.md), "His swing at a
  kind"). A ground is priced without its kills, and a pack with one is refused. The Tusker Temple holds them in 19 of 145
  slots. No ground of his ladder holds one.

**With no buff bot,** his own lines alone on him and the dirk in his hand, his ladder's ground of the level is not safe for
him from 15 on. The best paid of the grounds of his lower levels that is, with the experience and the kills an hour
(`SwordsmanPickDatTests`):

| Level | With a Handy Healing Kit in the pack | With none |
|---|---|---|
| 15 | the Redoubt: 240,000, 244 | the same |
| 20 | the Lodge: 378,000, 108 | the Redoubt: 260,000, 263 |
| 30 | the Lodge: 704,000, 201 | the Lodge: 501,000, 143 |
| 40 | the Lodge: 907,000, 259 | the same |
| 60 | the Cave: 1.11 M, 222 | the same |

The table asks no settings file. His first one closes the Redoubt after 19: its portal admits up to 20 (weenie 4935, SELECT of
`weenie_properties_int` type 87), so one who reached 21 inside and died there could not go back for his body. At 20 with no
kit he therefore takes the Holtburg Outskirts, by the same rating on that file: 90,000, 90.

## His goals

**Which quests are his** follows from what he can do, by the rule of every climber ([session.md](session.md) section 58, "Whom
a quest is for"). He is given 40 of the 45 quest files and the skill downgrades. `QuestOfferTests` holds the list, level by
level. His steps are walks, talks, uses, gifts, answers, pick-ups and fights, and for his sword a purchase, combines with one
roll and the way home by command: no spell and no lock to pick. Two of the files are his ladder's first steps, the way out of the
Academy and the Pathwarden chest ("Where he climbs"). The others are these:

| Quest | How it starts | His levels |
|---|---|---|
| Nen Ai's Pet Drudge | by himself, once | 5 to 17 |
| Worcer's Missing Heirlooms | by himself, once | 5 to 9 |
| Lubziklan al-Luq's Stolen Goods | by himself, once | 12 to 17 |
| The Sword of Lost Light | by himself, once, under the buff bot's round | 22 to 59 |
| The Atlan Sword ("The Atlan Sword" below) | by himself, once | 60 to 125 |
| The Smoldering Stone for a wand or a sword | by himself, once | 75 to 125 |
| Brighteyes's ten tusks | by himself, on the ground whose Tuskers carry the tusk | Female from 1, Male 5, Crimsonback 12, Goldenback 15, Redeemer 20, Liberator 25, Slave 30, Guard 40, Armored 50, Rampager 60 |
| The five daily kill tasks | by himself with `daily_quests` on; his first file has it off | Massein's from 35, Rothe's 40, Zahir's 45, Aidene's 53, Oorjit's 80 |
| The four Minor Stones | for the villa (`villa`, on) | any |
| Monroe's Stipend | by himself, every six days | any |
| The Four Stones of Jojii | by an order | 1 to 20 |
| The Blood Shreth and the Tusker Guard kill tasks | by an order | from 1 |
| Kleeoh's Waterfall Access | by an order | from 80 |
| The Shield of Yanshi | by an order | from 100 |
| Monty's Golden Chest | by an order | any |
| Menhir Research | by an order | from 50 |
| The Whispering Blade, Blue Aetheria, Chasing Oswald, Sir Bellas's gem, Yellow Aetheria | by an order | from 5, 75, 90, 125 and 150 |
| The full Academy route, a skill downgrade | by an order | any |

The words are those of the `[Quests]` section in his settings file, which can say another for each. **A start keeps the file
he has, and its words win over this table:** a quest it holds at `command` waits for an order. The launcher's line `settings
file: kept` names what differs from the first file. Only a start that makes him again (`-Recreate`) writes the file anew, and
it keeps the old one beside it.

The five that begin with the Whispering Blade have their legs in code (`MageMilestones`, `WhisperingBlade`), and their files
hold one walk. So the rule cannot read there what they ask. They are proved with the war mage alone and stay at `command` for him.

**Five quests are not his,** and an order for one is refused with the reason:

- The Atlan Wand: its reward asks for War Magic, which he never trains.
- Burun History, the Diamond Heart trade, Lady Aerfalle and the Repaired Shadow Stone: one of their steps is a recall by
  spell, and he casts no spell in the field. A recall that is only the way home can be the command for him, where its file
  says so (`home`, session.md section 58): the sword's two are.

**The Sword of Lost Light** is the first sword his ladder brings him. Six creatures in the dungeons of Holtburg, Yaraq,
Yanshi, Shoushi, Samsur and Rithwic carry a key each. Three chests in the Carved Cave near Zaikhal hold three more, the second
and the third behind the door of the one before. They open the Halls of the Lost Light, whose Guardian carries the Superior
Shield and the sword. Each goes to his hands as he takes it, and the dirk stays in his packs ("What his hands hold"). What he
holds decides where he goes on after a death, a restart or a trip, and the doors on his way are planned by his keys
([session.md](session.md) section 58, "A quest of keys and locked doors"). `LostLightWalkDatTests` walks every way of it.

- **From level 22,** the first at which he dies in under one of a hundred halls. Each figure below is his death chance in
  percent over the whole hall: 2,000 fights at each of the ten stops where the maps' tour wakes something (`fight-sim packs`,
  his build at the level with the dirk, the Round Shield and his first plate). The last stop is the Guardian's room: he, two
  Lich Lords and three Liches. The simulator plays no kit in a fight, so the kits were put into its loop by hand, with
  `HealPick`'s facts for a Handy Healing Kit: 50 health and his skill, under 60% of his health, 2.33 s each.

| Level | 20 | 21 | 22 | 23 | 24 | 25 | 28 | 30 | 32 | 35 |
|---|---|---|---|---|---|---|---|---|---|---|
| The bot's round and his kits | 1.70 | 1.05 | 0.35 | 0.50 | 0.10 | 0.20 | 0.10 | 0.00 | 0.00 | 0.00 |
| The bot's round, no kit | 99.55 | 99.35 | 98.70 | 97.95 | 95.75 | 89.75 | 72.15 | 52.10 | 32.45 | 17.25 |
| His own buffs and his kits | 100 | 100 | 100 | 100 | 100 | 100 | 100 | 100 | 100 | 100 |

- **Only under the bot's round.** Each walk in the cave and the Halls asks for as much of it as twice the walks and the fights
  up to the Guardian's death: 1,800 s before the cave, 600 s before the Guardian (`round_seconds`). With less he goes home
  for it and on from the keys he holds. A run that does not visit the bot leaves the quest alone. On his own buffs and kits he
  dies in 100, 78.31 and 29.40 percent of the halls at 40, 45 and 50, and in 3.40, 2.80, 1.10, 1.25, 1.00 and 0.80 percent at
  55 to 60. So 60 is the first level under one percent without the round.
- **Five of the six keys ask for no round.** On his own buffs at 22 he loses none of 2,000 fights against each of the largest
  packs there: seven drudges, eleven rats, three Hunter Shreths and three Shrethlets.
- **The Rithwic Crypt asks for 300 s of it,** for its eight Mire Phyntos Wasps. On his own buffs and kits at 22 he dies in 0,
  1.25, 9.45 and 32.25 percent of 2,000 fights against one, two, three and four of them. Under the round he dies in none.
- **An Iron Golem on the way to the cave is outrun.** It is level 160, and 0.3 percent of his swings land on it (`fight-sim
  matchup`). Four generators beside the run from Zaikhal bring a golem or its camp in 5.4 percent of their spawns, within 15 m
  of their spots (SELECT `weenie_properties_generator` of 21178 and 23146). One spot is 24 m from the cave's portal, so no way
  keeps clear of it. A golem runs 6.00 m/s and he 8.99 m/s at 22 under the round (`CreaturePace` over the dats), and a walk
  runs past what it outruns ([session.md](session.md) section 196).

**What a reward asks is bought.** An errand of his ladder that names the skill its reward asks makes it a goal of his
experience ([session.md](session.md) section 131). His Atlan Sword asks for 325 raw Heavy Weapons (SELECT
`weenie_properties_int` types 158 to 160 of 46094). By level 60 his own spend has 323 under the bot's `sword` round, and 326
with the sword's errand ahead (`WieldSpendTests`). A roll in an errand is a goal too: Alchemy is trained when the errand asks
for it, at 60 for the sword.

**The level stop can wait for his sword.** `-Finish sword` on `tools\climb.ps1`, or `finish = sword` in his settings file,
holds the stop until the errand that makes the Atlan Sword is done ([session.md](session.md) section 213). `all` names it with
the villa and the turn-ins. `wand` is a mage's word and is refused by name.

### The Atlan Sword

The Minor Smoldering Atlan Sword (46094) is the wand's job with another glyph, two other recipes and a check of Heavy Weapons
(`atlan-sword.json`, `AtlanSwordTests`). The file takes the wand's walks, combines and stone fetch as they stand. It deals 52
fire damage and casts seven lines of its own. At 62 a Tusker Guard falls to it in 1.4 s and to the Sword of Lost Light in 5.4,
37.0 M experience an hour of swinging against 18.0 (`fight-sim matchup 1629`, the build at 62, Superior Shield).

- **The hunt** is for 16 Pyreal Motes on the Nubilous Golems of the Crater Caves, one in 25 corpses (`weenie_properties_create_list`,
  0.04): 400 corpses on average. Its line prices it with the weapon his hands take there (`SwingHunt`). The golem takes 0.1 of
  a slash, a thrust and a blow, none of fire, 0.85 of cold, 0.8 of acid and all of lightning (`weenie_properties_float` 64 to
  70). So the hours are the weapon's (`fight-sim matchup 23082` at 60; no walk, heal or loot in them):

  | In his hand | A golem falls in | 400 corpses | He dies with three on him, with four |
  |---|---|---|---|
  | a sword of fire | never | never | |
  | Academy Dirk, Round Shield | 122.2 s | 13.6 h | 4.7%, 99.6% |
  | Sword of Lost Light, Superior Shield | 90.1 s | 10.0 h | 0.2%, 5.5% |
  | Frost Takuba, Superior Shield | 16.1 s | 1.8 h | 0.0%, 0.0% |

  The last column is under the bot's `sword` round, with no heal. With no line on him one golem kills him in 99.8% of the
  fights with the dirk and in 13.9% with the Sword of Lost Light, so the round is kept up on the hunt ("His own buffs"). A
  sword of cold stays in his pack there while he holds one that hurts both kinds, as his dirk does: the Cursed Wisps between
  the golems take no cold.
- **He sets out with a weapon that hurts the golem, or not at all** (`SwingHunt.Unhurt`). With a sword of fire alone the
  errand waits, the panel says for what, and he runs the next errand that is due (`AutopilotScenario.WeaponWait`). An order's
  hunt that finds itself there ends by name (`hunt-until:no-weapon-hurts`).
- **Without the buff bot he waits until he can beat a golem alone** (`AutopilotScenario.ErrandWeapon`, `SwingHunt.Priced`): on
  the weapon his hands take there, by the walls' own measure, heals counted and the 1% bar (`RatedSpotHer.Unbeatable`). At 60
  on his own lines with the dirk and a kit one Nubilous Golem kills him in every fight; under the round, in one in a thousand.
  A run that visits the bot goes: each visit renews the round, and a failed one holds the errand (`ErrandWaitsForRound`).
- **The last combine rolls Alchemy against 150,** and a lost roll burns the 16 motes: the errand starts again at the hunt. He
  raises Alchemy to the point where one more rank costs more than the lost rolls it saves (`RollWorth`, session.md section
  131). With, say, 6.87 M experience an hour given up and 170 Alchemy at rank 0, that is 249 (chance 0.951) for 299,911 experience
  when a set takes 1.8 h, and 265 (0.969) for 890,401 when it takes 10. The forge asks it again, on the skill as it stands
  there after the hunt, and never rolls under 0.80. `rolls_to_worth = off` in his settings file leaves him the war mage's
  two figures: 0.80 to set out, `plan_cast_chance` at the forge.
- **The errand waits for his skill,** as the wand's does. One already under way, or ordered, goes on without it: the made
  sword then stays in his pack, where no sale takes it (every quest's done item is kept), and the panel says why. Once his
  base Heavy Weapons is 325 his hands take it between two fights, on any ground where it fells the creatures fastest.
- **The Smoldering Stone is an errand of its own from 75,** with the sword made or not, as it is for a war mage. A stone left
  over goes into a writ for the villa. Both errands ask of the cave what the villa's fetch asks ("The villa beside
  Qwinnie's"), the sword's own once it is forged and the stone is the next thing to get: they wait while a creature of the
  cave is one he cannot beat alone, or the five Gouts that can come together are too many for him. A Gout takes nothing from
  the sword's fire, so he goes there with another weapon, and the question is asked for that one.

### The villa beside Qwinnie's

He wants villa 1422 at Mire Hill and no other (the owner, 2026-12-23): `villa_house = 1422` in his settings file. Its
guardian stands 103.5 m from that of 1423, hers. How a villa is bought and kept is every climber's
([session.md](session.md) sections 117 and 118). For him:

- **The price** is 2,000,000 pyreals, 5 Writs of Refuge and a Crude Lockpick, and 7 writs with the first rent. Two minor
  stones buy a writ, and four caves give a stone an hour each.
- **Nothing of it starts under level 50** (`villa_from_level`).
- **Taken by somebody else, it is waited for.** He buys no other, and looks again a buff cycle (45 minutes) later. Each
  look is a trip to Mire Hill and back. The one on which Qwinnie bought hers took 139 s.
- **A file that does not name it means it all the same.** With no `villa_house` line, or one that is refused, a
  swordsman's file reads 1422 (`AutopilotSettingsFile.SwordsmanValues`). Only `any`, or another villa's number, written
  there lets him buy another.
- **It asks two things of him.** Each stone's fetch is a quest, so his quests must fight with the sword. And no portal
  leads home from Mire Hill or a cave, so he needs another way home: a character without one is refused each of these
  trips (`TownNetworkTrip.Judge`, `no-way-back`).
- **It is on in his first file:** `villa = on`, and `auto` for the four stone fetches. `villa = off` leaves the whole of it
  alone.

**Under the buff bot's round all four caves are open to a sword at 50.** The table gives the health he loses of his 191
with these guards on him at once, no heal and no drink, and his chance of dying (`fight-sim matchup` on a build of his in
the Pathwarden plate, under the `sword` round; the guards are `landblock_instance`'s). With the Sword of Lost Light that
chance stays under 1% against all that can come together. With the creation's dirk it does too, except against the Stinging
cave's sixteen: his stamina runs out before they are dead, and at 0 ACE reads his defences as 0 (`Creature_Combat.cs`
`GetEffectiveDefenseSkill`).

| Cave | Guards | Sword of Lost Light, Superior Shield | Academy Dirk, Round Shield |
|---|---|---|---|
| Shivering | 8 Glacial Golems (14521) | 18.5, 0.0% | 23.4, 0.0% |
| Stinging | 11 Sewer Rats (7106) | 0.2, 0.0% | 1.3, 0.0% |
| | 3 Mosswart Soul Trappers (8430) | 0.4, 0.0% | 0.6, 0.0% |
| | 2 Mosswart Zealots (8429) | 0.0, 0.0% | 0.0, 0.0% |
| | the 5 Mosswarts at the mouth (`--pack`) | 0.5, 0.0% | 0.6, 0.0% |
| | all 16 (`--pack`) | 16.4, 0.0% | 147.8, 4.9% |
| Sparking | 8 Sufut Zefirs (7128) | 47.2, 0.2% | 51.6, 0.0% |
| Smoldering | the 5 Gouts (21164) that can come together | 48.0, 0.0% | 65.3, 0.5% |
| | all 7 Gouts | 96.6, 3.3% | 124.5, 9.8% |

A Gout sees him, and wakes for its kind, within 20 m (`weenie_properties_float` type 31, `Creature.AlertFriendly`). The
three at the mouth stand 16.8 to 17.2 m from two of the room's four, and 23.7 to 24.4 m from the other two. A Sewer Rat
sees him within 22 m: where the five Mosswarts stand, six to nine of the eleven do.

**A cave is passed by while one of its creatures is one he cannot beat alone** (`StoneCave.Guards`), by the measure that
makes a creature a wall to his walks (`UnbeatableWalls.WhyNotAlone`). The rule is every climber's, for
every errand that still fetches the cave's stone (`WritFacts.CaveAhead`). A Gout takes nothing from fire. With a fire weapon
in his hand the Smoldering cave is open while a weapon of his packs hurts a Gout, his dirk or another sword
(`RoleHands.OnlyPackHurts`): the walk to the stone takes that one in hand before he sets out (`QuestStation.HandsForCave`),
and his hands are judged on the cave's creatures until the errand ends. The walls are then read again with it.

**For one who swings it is passed by too while he cannot beat all that can come together** (`StoneCave.Together`,
`UnbeatableWalls.WhyNotTogether`): 8 golems, 9 rats with the 5 Mosswarts, 5 Gouts, 8 Zefirs. The measure is the same one,
his chance of dying with his kits over 1%. It is read again whenever his buffs or his weapon change, and the villa asks it
at the end of a town trip, after the bot's round. With the Sword of Lost Light under the round no cave is passed by at 60,
and at 40 the Stinging one is, for his stamina. On his own lines at 60, with the creation's dirk, he beats each creature of
the Shivering, the Stinging and the Sparking cave alone and none of the packs (`SwordsmanRatingDatTests`). The villa then
waits for the round, a better weapon or another level. A war mage's packs are not asked: the rating of a pack on her is
harsher than her live fights there were.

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

- **His window** stands off the desktop, so he can play beside another game.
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
  included (`JourneyPlan.FirstJourneyUnderPolicy`). A line the file leaves out has his value, not the war mage's
  (`AutopilotSettingsFile.SwordsmanValues`): a missing bank line never makes him bank with the buff bot.
- **His desk** is `cache/avatar/hazzard`, and it takes orders: `pwsh -File tools\order.ps1 -Run hazzard <order>`
  ([commands.md](commands.md)), given in the checkout he was started from. He goes to a hunting ground by himself, and to
  one of your choice by an order (`hunt`). Which quests are his, and which of them wait for an order, is in "His goals".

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

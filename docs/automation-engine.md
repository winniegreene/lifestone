# The one engine: who decides what in the automation

M6 item 16 (m6-plan.md D139, the owner, 2026-11-17). The automation's decisions were built once per process: the fight,
the travel legs, the quest steps, the trips and the death handler each carry their own copy of the mana work, the
fight-back, the loot and the wear. This document is the design that gives each decision one owner, the order the copies
are removed in, and the tests that stop new ones. It is read with [session.md](session.md) (the outer loop and the
stations as they stand) and [milestones/m6-derived-rules.md](milestones/m6-derived-rules.md) (profiles hold facts only).

`S/` is `src/Lifestone.Client/Session/`. All of this is engine-agnostic client logic; nothing new goes in the Godot
project.

## M6 decision ownership

For a running station, `ActivityDirector.Select` gives death first priority, then ground combat or a nested
quest fight. A pending guard action finishes before the quest fight takes over. Both combat paths ask
`FightRetreat` when to leave. Travel and quest legs use `Skirmish.OnWalk` and consume one stop reason
through `WakeReachWalk.TakeStop`. A cancelled portal approach releases its reservation.

The director reads `LadderKillTask` for steering and round state. A pending turn-in keeps the round
occupied across a ladder restart. Inventory decisions use the completed outfit search snapshot.
A cancelled search cannot clear the protection on a new find.

Orders and task changes share the same checks for pending stops, trips, recovery and experience spending.
An order that leaves the ground still needs the departure lull. A pending retreat keeps control until the
fight can leave. A level change, a gear requirement or a finish goal starts one `ActiveSpend`. Its cause,
the action and any Arcane Lore reading travel together until completion or cancellation. `AdvanceSpend`
ticks the action and routes refusals to the original caller's policy.

### Combat decisions and regression checks

A ground or nested quest fight runs through `FightScenario`. Travel, quest walks and the heal station
enter `Skirmish`. A skirmish uses a `FightScenario` for decisions without starting a second scenario.
Both controllers build the attack with `FillSnapshot` and `ScoreAttack`. They submit casts through
`CastAttempt`, including retries. A host cannot supply its own cast implementation.
The ground rating and fight simulator use `FightScenario.PriceForecast` to build a single-target
snapshot, then share the live fight's `CombatAttack.Price`.

| Decision | Shared code |
| --- | --- |
| Attacker order, target changes and ring placement | `CombatTargets`, `TargetSwitch`, `CombatGroup` |
| Element, spell levels, drains, vulnerability and spell costs | `CastElement`, `WarBoltPick`, `CombatAttack`, `FightPicker` |
| Line of sight, repositioning and Life Magic fallback | `ShotLedger`, `Skirmish.Blocked`, `Skirmish.SpotRound`, `FightScenario.ChooseLife` |
| Busy, fizzle, refusal and resisted opener handling | `CastAttempt`, `ProjectileRequest`, `NoteProjectileResult`, `RefusedForGood`, `RetryOpener` |
| Pending damage, cheaper finishers and the next legal cast frame | `ProjectilesInFlight`, `WarBoltPick.TrackBolt`, `WarBoltPick.Finisher`, `WarBoltPick.CanFollow`, `ActionApi` |
| Mana and stamina, transfer and refill levels, drains, drinks and cheaper attacks under fire | `FightScenario.BoltNeedsMana`, `FightScenario.ManaOrderStep`, `ManaOrder`, `VitalsPolicy` |
| Emergency threshold, drinks, drain target, healing spell, level and outcome | `FightEmergency`, `EmergencyDrinks`, `EmergencyHealing` |
| A finishing bolt versus healing | `FightPicker.Finishing` with the chosen heal's rate and duration |

The guard can ask the active skirmish about a prepared or airborne bolt. The skirmish retains control
of the cast and withdraws the offer when it ends. A skirmish gives the shared fight recovery code its
current attackers, spell and vitals. Both controllers run the same recovery decisions and cast steps.
Under fire, both check whether a transfer will still pay after the next shot. The route owns navigation,
retreat and whether there is a safe place to stop when no combat action can pay for the next spell.

Combat can run without a hunt route. A skirmish supplies observed attackers, carried inventory
and the job's level cap. It never resolves a default hunting ground. Both controllers read creature
attributes by class from the world table. A route can provide missing values, measured swing times
and reserved stock. An unscored opener is skipped. Fixed-spell arena runs keep their test inputs.

For ordinary level-up hunts, the active rating pass generates a set of eligible creature classes
from reachable spawns and the character's current abilities. The fight and its tour take the same
snapshot at the start of a hunt. A later plan can change the tour while preserving observed kills
and respawn times. See [target selection](rating.md#live-hunt-targets) for eligibility and fallbacks.
The route still owns access, movement and danger exclusions. The job owns quest and loot objectives.

Run the client tests when changing combat. `CombatArchitectureTests` checks compiled calls from both
controllers, the set of skirmish hosts and the direct cast sites. `EngineRatchetTests` limits duplicate
decision sites. `CombatParityTests` and `QuestSkirmishTests` compare actions on matching observations.
For a new combat decision, add the shared owner and both required callers to the architecture checks
and exercise both controllers with the same inputs. A call alone cannot prove that its result was used.

## 1. What was found (m6/15 at 93d25f9e, 2026-11-17)

| Decision | Copies |
| --- | --- |
| Fight back an attacker | 5 loops: the fight (`FightScenario.SelfDefence`), the travel leg (`TravelLegSafety.FightBackCore`), the quest kill loop (`QuestStepLeg.KillLoop`), the heal station, the death trip |
| Who attacks her, who is in reach | 8 detectors, with reaches of 20, 24 and 40 m and different quiet windows |
| The heal | 6 or more, each with its own lines |
| The mana | 5 engines (`ManaOrder`, `ManaLoopRule`, `VitalsPolicy`, `RechargeRule`, the travel dances), 5 copies of the Stamina to Mana level list, 4 rest loops, 3 way-out reserves |
| A target's health | 2 models; the fight's own read assumes 400 health and Magic Defense 0 for a creature outside its ground's list |
| A buff pass | 9 construction sites |
| What may be sold | one table (`PackRuleBook`) and 4 older lists that never ask it |
| The purse, free slots, capacity, the trip verdict | 5, 4, 2 and 3 a trip |
| A buy | 5 sequences; only the town trip's changes trade notes when coin is short |
| Wear | 6 constructions of the judge, 40 wield sends in 16 files |
| Creature facts | 3 tables, hand fields in 19 profiles, 74 pinned awareness ranges, run-time joins from the dats; no generator |
| Where she is and what she is doing | spec arguments as strings, side channels on `JourneyFacts`, private flags, and the character's name as a mode switch |

What is already one and stays: the outer loop (`AutopilotScenario`), the wire-fed inventory model the panels read
(`PlayerInventory`), the survival layer over every state but the fight (D119, stage 1; since E3.1 a quest's sub-fight is the fight's case, section 5's E3 row), the pure rules in `S/Vitals`,
`PackRuleBook`, the town trip (`ResupplyRun`), the wear judge and its scores, the corpse looter, and the one owner of
the rung (`RungOwner`, D93).

## 2. The design

1. **The bestiary.** One record of a creature kind's capabilities by weenie class, behind one reader: identity, the three
   vitals and their rates, defences and resistances, attacks and the spell book, timing facts, movement, awareness,
   reward, body. A `bestiary` command of `tools/fight-sim` writes the tables from the pinned world database (read-only),
   through ACE's own models. The tables stay one file a source table, with one `sources` header. What only the dats
   hold (attack timing, pace, the body's height) stays a run-time join. What neither holds is learned live, kept in a
   small checkpointed layer and logged by name.
2. **The threat board.** One picture a session of who attacks her, who is in reach and what each kind's hits cost, with
   one model of a target's health and one reader of the damage lines. It hangs off the session's state, not off a
   scenario: a scenario is rebuilt at every rung move.
3. **The survival layer over everything.** The heal, the drain, the mana, the rest, the way-out reserve and the leave
   are decided in one place for every activity, the fight included (D119's stages 2 to 4). The fight stays the
   executor and asks.
4. **One combat entry.** A combat brief says why she fights: hunt a ground, clear named kinds, recover a corpse, defend
   and go back, or pass through (D137: run past what she outpaces, fight when caught or blocked), with whether she may
   pull and loot, a time box and where to return. Two bodies carry it and share every decision above:
   - the fight scenario, on a mapped ground (it needs a profile, a tour and a walker);
   - the skirmish, anywhere else: the travel leg's fight-back as an engine of its own. It already has no heal inside
     and publishes its reserve for the layer.
5. **The quartermaster.** One service a session over the inventory model: the views (counts, purse, free slots,
   capacity, the load line), the keep, sell or drop verdict (`PackRuleBook` alone), one ledger of needs, one trip
   verdict carried through the trip, one buy (with note-changing, for every caller), one wear (one judge, one wield
   routine). An activity posts a need; it runs no sequence of its own.
6. **The thin director.** The outer loop keeps one order: the person, death, survival, the combat reflex, the
   quartermaster's needs, then the task's subroutine. A task (hunt a ground, a quest's steps, a walk, a buff pass, a
   villa errand, a steer order) states what it wants. One context object replaces the side channels and the name
   checks: how a character plays is data on the character.

The melee and archer paths (`HuntScenario` and its helpers) are left as they are; the joints above are shaped so they
can come under later.

## 3. The method

- **A strangler, never a rewrite.** Each slice ships and deletes the copy it replaces.
- **Shadow first.** A new decider runs beside the old one on the live climb and reports where they differ, on change
  only and without allocating; after one live gate it takes over by an option; then the old path goes (a new judge is
  report-only in its first gate).
- **Ratchets.** `tests/Lifestone.Client.Tests/Repository/EngineRatchetTests.cs` counts, for each concern, the lines
  that still decide it outside an owner, and holds every file at its ceiling (`engine-ratchets.json` beside it). A new
  copy fails the default tests. A stage lowers the ceilings it earns. Only a merge of work written before the ratchet
  raises one, by name in its message. A ceiling equals its count: a fold that lowers a count lowers its ceiling in the
  same commit, and `No_ceiling_stands_above_its_count` fails for a ceiling above its count. Where the harm is that
  several places ask one verdict, the test counts the asks too (section 8).
- **The settings lock.** A switch that is a rule of play belongs in her settings file ([session.md](session.md) section 220).
  `tests/Lifestone.Client.Tests/Repository/PlaySwitchRepositoryTests.cs` holds every switch of the option catalog: a row of
  the file, no rule of play (with why), or a rule not yet in the file. That last list only gets fewer.
- **The score.** `pwsh -File tools\ratchet-score.ps1` prints the decider and ask lines the ratchet holds against the commit
  the effort began from, the lines closed, the lines newly counted (a fold that exposes reads the ratchet did not count
  before shows them here, not as a rise it hides), and the rule switches still outside her file.
- **Readers.** A file that calls a counted line only to play the owner's rule offline, in a sum, is a reader of the
  owner and not a copy of the decision: it decides nothing in play. The test's `Readers` list names each with its
  reason, counts none of its lines and gives it no ceiling. A reader lives under `S/Rating/`, holds no session and
  sends nothing, and the test holds it to that. Today: `S/Rating/HealedFight.cs`, the rating's fight with her heals,
  which asks `HealPick.ChooseNow` for each cast of its chain ([rating.md](rating.md), "The fight with her heals").
- **Numbers from the corpus.** A changed fight number has a `tools/fight-sim` note first.
- **Beside a live climb.** New files and thin call-site edits in the two files live fixes land in (`AutopilotScenario.cs`,
  `FightScenario.cs`); block moves right after a merge; the log tokens `guard:`, `survival:`, `fight-back:` and
  `emergency:` keep their names; the session's ledgers and the checkpoint keep their meaning across a restart.

## 4. The ratchets (2026-11-17)

| Concern | Lines counted | At writing | Owner to come | Stage |
| --- | --- | --- | --- | --- |
| ThreatDetectors | a read of a defence event; a new `AttackWatch` or `HostileWatch` | 23 in 15 files (24 in 16 since E2a: the board's own one read is counted) | the threat board | E2 |
| HealDeciders | `HealPick.Choose*`, a new `FightEmergency` | 4 in 4 (the rating's `HealedFight.cs` is a reader, not counted: section 3) | the survival layer | E3 |
| ManaDeciders | `ManaOrder.Decide`, `ManaLoopRule`, `RechargeRule`, `VitalsPolicy.Plan` | 20 in 5 (19 in 6 now: the buff cycle's two asks go through `BuffCycle.DecideMana`) | the survival layer | E3 |
| BuffPasses | a new `BuffCycle` | 9 in 6 | one owner of a pass (`BuffPasses`: every cycle on the session's armour memory, one reading cycle a session; 1 in 1) | E4 |
| BoltPickers | `WarBoltPick.Choose*`, `WarSpellPicker`, `FightPicker` | 11 in 6 | one bolt pick | E4 |
| VendorSends | `Actions.Buy`, `Sell`, `OpenVendor` under `S/` | 25 in 8 (6 in 2 now: the counter's one send of each kind, and the melee and archer paths' 3; every shop open, buy and sale of the session sends through `VendorCounter`: `Open` with its check after for a coroutine, `SendOpen`, `SendBuy` and `SendSell` for a caller with its own checks) | the vendor counter | E5 |
| WieldSends | `Actions.Wield`, `Unwield` under `S/` | 40 in 16 (15 in 7 since E5e1: the wear service's own two sends are counted; 13 in 6 since E5e2: the fight's replace in hand; 5 in 2 now: the fighters' recharge swap and the build scenarios send through the wear service, and the melee and archer paths' 3 stay) | the wear service | E5 |
| EquipJudges | a new `SelfEquipJudge` | 6 in 6 (1 in 1 since E5e1: the factory's own construction) | one judge factory | E5 |
| TripVerdict | a new `LogisticsCounters` | 7 in 6 (1 in 1 since E5d: the trip desk's one construction) | one trip verdict | E5 |
| PackViews | `FreeSlots(`, the coin property, `EncumbranceCapacity(` under `S/` | 101 in 47 | the quartermaster's views (`PackView.Capacity`, `PurseView.Coin`; 22 in 11 left: the two views, the sources the read model and the stand-in world write, and six log texts that name the property) | E5 |
| SaleDeciders | `PackRuleBook.Classify(`, `VendorStock.Unsellable(`, `NotSellable(`, `IsKeptAside(`, `WhyKept(`, `_notForSale`, `SaleItemsBefore(` under `S/` | 23 in 12 (written by E5c, on m6/14 alone; 3 in 3 since the drink surplus asks the verdict (`SaleVerdict.Unsellable`; `NotSellable` and `NoCasters` are gone): the verdict's own read, 1; the melee and archer paths, 2. It was 5 in 5 since Q11 (`SurplusDrinks`' `NotSellable`, 2). It was 14 in 8 since E5c2: the trip's old list and its guard, 10 lines in 4 files; the wear pick's kept burden, 1; the verdict's own read, 1; the melee and archer paths, 2) | the sale verdict (`SaleVerdict.Of`) | E5 |
| LullReads | a read of the last hit's time (`LastHitAt`) under `S/` | 9 in 2 (18 in 6 when written): the board's own 8 and its shadow's 1; the task fight-back, the walk's dance, the steer picture and the outer loop's watch read `ThreatBoard.Lull`'s `LastAt` and `LastBy` | the threat board's lull (`ThreatBoard.Lull`, asked through `HostileWatch.Lull`): a lull means no hits | E2 |
| CreatureReaders | `CreatureTable`, `CreatureResists`, `CreatureSkills`, `CreatureAwareness`, and from E1d `CreatureBehaviour` | 25 in 15 | the bestiary | E1 |
| NameAsMode | `IsClimber`, `ClimberName`, `PicksByNet` | 59 in 33 (4 in 2 now, all identity: the two climbers' default names, `MageTemplate.cs` 2, and the two climber plans' characters, `JourneyPlans.cs` 2; no decision branches on either) | the context object (E6, not started): how a character plays is its own settings file's, `GameState.Policy` | E6 |
| RoleAskedByName | `CharacterPolicy.For(` | 51 call sites before the role moved into the character's file; 0 now: the role table (`For`, `RoleCalled`, `RoleNames`, the three static policies) is gone, `CharacterPolicy.Of(AutopilotSettings)` makes the policy from the file's `plays_as` and its keys (`cheat_free`, `banks_with_buff_bot`, `endurance_for_coordination`, `look`; [session.md](session.md) section 220, "Who she is"), and every site reads `GameState.Policy` or is handed the policy by its caller | the state's policy (`GameState.Policy`): a character built under any name plays as its own file says | E6 |
| WarMageNamed | `LadderLoader.WarMage`, `BuffProfiles.Climber` | 41 in 26 (127 in 68 before a second kind of climber): the war mage's own rules, and reads with no character at hand | the character's role: `LadderLoader.For(CharacterRole)` and `CharacterRole.Buffs` ([hazzard.md](hazzard.md)) | E6 |
| ContextSideChannels | the `JourneyFacts` channels, spec-argument reads | 64 in 13 | the context object, the brief | E6 |
| KillModels | a war bolt's skill bonus worked out by hand (the mark of a mean hit), the logistic of a skill check | 3 in 2 (8 in 7 when written, 13 before the first fold): the owners' own lines (`KindRating.cs` 2, the hit and its one-hit share; `ManaConversionModel.cs` 1, the one skill curve); the heal kit's, the stand-in's, the recipe's, the wear score's (at 0.07 and 0.03) and `GearCasts.Chance` ask `ManaConversionModel.SkillChance` | the rating (docs/rating.md, "Her bolt on it") | R5 |

The counts are the larger of each file's on m6/14, m6/15 and m6/long-run, so all three pass as they stand.

The questions the 2026-12-08 audit found answered in more than one place are concerns too; section 8 lists them with
their owners.

## 5. The stages

Lane A is combat (E1, E2, E3, E4, in that order). Lane B is the quartermaster (E5), beside it, except its slices that
edit the fight's loot step or the outer loop's trip verdict, which wait their turn with lane A.

| Stage | What | Proof |
| --- | --- | --- |
| E0 | This document, D139, the ratchets, a baseline from the live run | the default tests |
| E0b | The climb runs headless: the kit rebuilt at a rung move comes from a factory in the client, where the play host's own code does it today Status 2026-12-08: built and proved over the tests' scripted world only (`HeadlessClimbScenario`); never run against a server (`TODO(engine-headless-climb-live)`). | a headless test that climbs across one rung move; later shadows replay a whole climb offline |
| E1 | The bestiary: the facade over today's readers; the fight's own target read through it (the assumed 400 health goes); the generator, first reproducing today's tables exactly; the new columns (awareness, tolerance, friends and foes, experience, Run, the stamina and mana pools, the rates, drain resistances, scale); the readers moved one at a time; whether a hovering creature can be told from its body in the dats. Status 2026-11-17: the facade (E1a) and the generator (E1c: `fight-sim bestiary --check` writes the three tables again byte for byte, [fight-sim.md](fight-sim.md) "The bestiary") are in; the new columns are a fourth table, `creature-behaviour.json`, whose values the facade's record holds beside the ones the automation reads today (E1d: no reader moved; of the 47 kinds the profiles name, 37 are avoided at ACE's default 18 m where their own range is 15 to 30 m); the walker's creature feed reads a kind's own range beside the pinned one (E1f: `--walk-awareness=pinned|own`, default `pinned`, so no walk changes; in shadow it names each kind seen whose two ranges differ and, once a travel leg, the creatures passed inside their own range and outside the pinned radius with how many were then among her attackers, every line starting `awareness-shadow:`; the flip to `own` waits for a live gate, section 6); no number of a creature is assumed without a word outside the fight either, and the tables' holes are closed (E1e: a spell's resist is one function, ACE's own roll for a Magic Defense of 0 too, `Vitals/ResistRoll`; the legs name what they assume of a kind once a leg, `LegKindRead`; a creature's maximum health is ACE's for a weenie with no MaxHealth row or no Endurance, 623 kinds; the cattle are kinds, 17 weenies of WeenieType.Cow; the heartbeat's seconds are a column and the rates read a second) | the generator's parity; every weenie class a profile names unchanged or listed; `fight-sim creature` against the facade |
| E2 | The threat board, in shadow beside `HostileWatch`, then every detector reads it; one target-health model; one fullest-creature pick. Status 2026-11-17: the board is in and decides nothing (E2a: `S/Threat/ThreatBoard.cs`, one a session, hung off the session's state, fed once from the event bus through one reader of the damage lines, `ThreatLines`; a query's parameters are the detectors' differences, `ThreatQuery`: the reach, the quiet window, whether only a hit counts or every attack heard, whether the ground's target list counts without a hit, whether only attackers count). It stands in shadow beside the two detectors asked most: the outer loop's `HostileWatch.InReach` and the travel legs' attack watch (the attackers present each frame of a walk, and the lull test). A difference is one line when it appears, changes or ends (`threat-shadow: outer-loop: ...`, `threat-shadow: travel-leg: ...`, `threat-shadow: travel-leg-lull: ...`); the cycle line closes with `threat_shadow_agree=` and `threat_shadow_differ=`, and a travel leg writes the same two fields on a line of its own at its end. No detector reads the board yet, and no option turns the shadow off. E2b: every read of who is near takes a creature where it is drawn (section 6, `TODO(engine-threat-flip)`), and the rest of the detectors stand in shadow, each as one board query of its own reach, window and count (`S/Threat/ThreatDetectorShadow.cs`), one lane each: `fight-defence` (the fight's self-defence list; its presence reads ask the board since Q3, and its count has the lane `fight-attackers`), `fight-refresh` and `fight-awake` (its buff refresh's hostile read and awake read), `fight-pull-rest`, `keeper-awake`, `heal-station` (the pre-check), `quest-steps`, `death-path` and `death-corpse-leg`, `travel-fight-back` (the fight-back's pick), `retreat` (the retreat line's attackers) and `vitals-guard` (the guard's attackers on her). The cycle line's two fields now carry the outer loop's three lanes (the watch's, the retreat's, the guard's) and the travel leg's line the pick's with the walk's; a fight, a rest of the keeper, a heal pre-check, a quest leg and a death handling each write one line of their own at their end (`threat-shadow: <owner>: its asks: threat_shadow_agree= threat_shadow_differ= (agreed/differed by detector: ...)`). E2d: one picture of a target's health stands on the board and decides nothing (`S/Threat/HealthPicture.cs`, `ThreatBoard.Health`): a creature's maximum from the bestiary, corrected by the creature's own appraisal; its health that maximum less the damage her lines report, with the server's health updates and appraisals as the base and the creature's own regeneration between them, from its kind's rate a second. It is fed once from the event bus and by the casters of her drains, survives a fight's and a leg's end, and forgets a creature at its death or removal. The fight's model and the guard's and the legs' answer every read as before; beside each read the picture is asked for the same creature, one lane a reader (`S/Threat/HealthShadow.cs`: `fight-picker`, `fight-opener`, `fight-drain`, `fight-life-through`, `fight-mana-loop`, `fight-policy`, `fight-yield`, `fight-emergency`, `fight-war`, `guard-fullest`, `guard-race`, `guard-kill`, `travel-fight-back`, `travel-life-strike`; the last five gone in Q5, whose readers ask the picture itself). A difference beyond the tolerance (a point, a hundredth of the larger maximum, or one heartbeat's regeneration of the kind) is one line when it appears, when its cause changes and when it ends (`health-shadow: <reader>: <name> 0x<guid>: its model says H1 of M1, the one picture says H2 of M2 (<why>)`, the causes: the maximum, regeneration, a server update one did not take, damage one did not hear); a fight and a travel leg at their end, and the outer loop for its guard beside each cycle line, write their asks on a line of their own (`health-shadow: <owner>: its asks: health_shadow_agree= health_shadow_differ= (agreed/differed by reader: ...)`); the cycle line and the verdict lines keep their shape. The fullest pick (E2d): the comparison "is this one fuller than the best so far" is one function (`S/Threat/FullestPick.cs`), and each pick is a rule of its own numbers (`FullestRule`: the vital and its unit, the band, the tie, the floor, what an unknown counts as): the fight's emergency and its drain rule (one pick with two reaches: the health share, the nearest among those within a hundredth of the most), the ring's anchor (the health share, the picked target among equals), the mana loop's stamina source (the stamina, more than none, the first met among equals) and the vitals guard's drain target (the health a drain takes, the first met among equals). Each picks the creature it picked before, held against its old comparison over mixed creatures (`FullestPickTests`); each site still gathers its own candidates (section 6, `TODO(engine-fullest-gather)`) | a report-only live gate, then the flip against the baseline |
| E3 | The fight under the survival layer, one rule a slice: the shadow hook; the mana loop and the stamina drain; the drain rule and the heal; the emergency pick; leaving and the one way-out line. Decided first: what the guard does above a quest's sub-fight, where two heal deciders run today. Status 2026-11-17, the shadow hook (E3.0): the rule answers a fight (`S/Autopilot/SurvivalRule.Fight.cs`, `DecideFight`, pure: a lost race handed over, leave; about to die, heal by her own spell or by a drain on the layer's pick, or leave; cannot finish these attackers on the mana she has, take mana by the better sum of the press and of the stamina drain with its press, or leave; else go), and decides nothing: the den-fight station gives the fight the ask (`FightScenario.Survival`, null in every other construction), and beside each of its own deciders the fight asks and compares (`FightScenario.SurvivalShadow.cs`; each decider keeps its body under a name that ends in `Own`). The ask reads her attackers from the board (`ThreatBoard.Gather`), their health from the one picture and their stamina from their appraisals, and prices the means on the layer's own picks (`SurvivalRule.FullestHealth`, `FullestStamina`: the one fullest pick). Four sites: `emergency`, `drain`, `mana-loop`, `way-out`. A difference is one line when it appears or changes and one when it ends, at most one a site a second (`survival-shadow: <site>: the fight <move>, the layer says <verdict> (<why>; the numbers)`); a fight's first ask names the fight's lines, and its end writes `survival-shadow: fight: its asks: survival_shadow_agree= survival_shadow_differ= (agreed/differed by site: ...)`. The line pairs the two answer by, the guard over a sub-fight and the order of the flips are in section 6. One healer in a sub-fight (E3.1), a STAGING STEP and not the end state: the owner's rule is that keeping her alive is one layer above quests, walks, trips and fights, with the fights moving under it in stages (D119); E3.1 moves nothing under the layer. It makes a quest's sub-fight and the ground fight ONE case, so that each later stage flips one decider once, for both. While the Trip state's station steps a `FightScenario` with its emergency on and no stop asked (`IStationSubFight`, `FightScenario.EmergencyOn`), the layer's frame is not run (no heal pick of the guard, no wait), as in the Fight state; the outer loop watches it as it watches a ground fight for what is about her staying alive (`S/Autopilot/AutopilotScenario.SubFightWatch.cs`): the retreat on the fight line read on the sub-fight's own ground, the lost race, the mana way out with its reserve armed in the fight, each a leave carried out as the layer's leave (`failed:quest:<key>:retreat:<token>`, home by Lifestone Recall for the race and the way out) that keeps the quest callable as a ground fight's retreat goes back out (called again from home after the keeper's pass and her buffs; the ground fight's own rule for the quest: a leave for supplies fails nothing, the first leave about her staying alive fails the quest and sets it aside for one buff cycle, `failed:quest:<key>:retreat:<token>`), and the health floor, which holds the station for the keeper's heal in place only with no hostile in reach. The ground's own stop reasons are not asked. A ground fight is unchanged | a report-only live gate a rule; deaths and kills an hour against the baseline; for E3.1 a quest with a kill step: the fight's own `emergency:` lines, no `guard: trip:` line while the fight runs, `survival: trip: stand-down:` once a sub-fight, any leave by name |
| E4 | The combat brief in place of the fight's spec arguments; the skirmish moved out of the travel leg unchanged; the heal station and the quest steps' defence on it; the named-kill loop's casts through it; one bolt pick; one owner of a buff pass Status 2026-12-08: not started. | a recorded travel leg with a fight-back replayed before and after; a live errand |
| E5 | The views; capacity with augmentations (its own sourced slice); the vendor counter for every buy; the sale verdict from the rule book alone; one trip verdict; one judge and one wield routine; the needs ledger. Status 2026-11-17, the sale verdict (E5c): the town trip's sale list is the verdict's (`SaleVerdict.Of`; every filter of the sale is a row of the table, [pack-rules.md](pack-rules.md)), proved equal to the old filters item for item on every trip the tests run, and guarded in production for its first live gates (the old list is made beside it once a sale: `sale_parity=agree`, or an error line, `sale_parity=differ:N` and only the items both lists offer are sold); the field's make-room rule, the trip trigger's sale estimate, the start-up audit's sale gate, the trip's junk drop and the item mana drain's never-list ask the verdict too (E5c2: each a named behaviour change, [pack-rules.md](pack-rules.md) "Who asks the table"; the field keeps three named differences of its own in one place, `CantripRoom.FieldKeep`: a piece not appraised, a useful great cantrip of any family, a drink she uses); outside a trip the verdict's context reads the every-spell rule's scroll keeps and the drinks a trip's budget would sell from the places the trip reads them (`EverySpellKeep`, `PackBudgetRead`), and the job states who she is, the SpellTable and its facts once a session (`S/Quartermaster/SaleDesk.cs`); a class ACE refuses to buy has a row (`unsellable-class`); the report-only shadow E5c put beside the copies is gone with their own rules (section 6 for what still stands beside the verdict). The wear judge (E5e1): every site asks one factory (`S/Quartermaster/Wardrobe.cs`, `Wardrobe.Judge`) and states what it stated before (`WearJudgeAsk`), so no answer changed; the differences between the sites are named there and listed in section 6 (`TODO(engine-wear-differences)`). One was settled: a gear keep reads the chance the fight casts at, which the job states once a session (`Wardrobe.KeepCastChance`; the level up job: the ladder's `plan_cast_chance`, D41), where the town trip read 0.9 whatever the job. The wield (E5e1): one routine beside the judge (`S/Quartermaster/Wardrobe.Wield.cs`, `Wardrobe.PutOn`: the piece held and not worn, what blocks the slot off first, the slot by `WieldSlotChoice`, one wield, the worn state read after, a refusal by name), a coroutine in the vendor counter's shape; the town trip's gear and leather passes, the worn items' rewear, the quest steps and the Pathwarden station yield from it and keep their own lines and counters; the tick-driven callers (the recovery table, the worn restorer, the death handler, the fight's wear on loot, the bind leg) take its first half (`Wardrobe.Send`) and read the state themselves; what is left is in section 6 (`TODO(engine-wield-sites)`). One answer (E5e2): the session's wardrobe builds the judge from the session (who she is, her level, her book and skills, what is lit on her), the ground and the job, and a site passes no piece of it (`Wardrobe.For(state).JudgeOn(ground, spells)`): the useful cantrips are the keep-aside in force for her, the element the rung's then the plan's family, the armour scored against the ground's damage types, the caster terms the ladder's, the lit pieces read, the held-back casters one memory a session, each for every site (the trip, the worn restorer, the fight's own loot judge, the autopilot's caster pick). Two named rules stay in the factory: the gear keeps ask the element (`KeepJudges`), and a rearm where no job stated a ground judges on none (`RearmJudge`; the autopilot states its ground at its bind). The owner's rule is a guard on every judge of a session: a worn piece that casts a great cantrip useful to her is never taken off for a piece that casts none, in the armour rule and in the wear pick. The gear keeps read the chance the fight is built with (the command line's `--buff-cast-chance` when given). The fight's replace in hand sends through the wear service. The trip verdict (E5d): the logistics counters are built once for a ground of a session (`S/Quartermaster/TripDesk.cs`, `TripDesk.For(state).On(ground)`), where seven places built their own with different arguments, and every site asks that set: the outer loop's trigger, the fight's floor read, the logistics station, the town trip, the buy-trip and the panel. A scenario is built before its first step, so it states its counters and the desk adopts them at the first step (`AutopilotScenario.Trips.cs`). The reads that must move nothing (the panel's, the audit's kit read and the buy-trip decision after it, the fight's floor read) ask a reading twin: a second set built by the same line from the same statement, on which a learn hold is asked and never released; no count is shared with the set that decides. What a caller states to the deciding set reaches the twin too: the floor-only lines, the order lines, the spare keeps a visit sizes (`TripDesk.SizeSpares`), so the two judge a line alike (`LogisticsCounters.OutlookOf`; docs/session.md section 212, "One judgment"). The schedule's mark and a visit's cut keeps stay on the deciding set alone: the twin is never asked about the schedule, and the cut keeps end inside the visit. What the seven read differently is listed in the desk's summary; no decision changed with the move: the floor-only lines are the same whichever foci she is read to hold on every ground of the catalog (`TripDeskFloorDatTests`), the job's statement of them stands and a site that reads them differently is named (section 6), the visit's cut keeps end with its buy list (`LogisticsCounters.UncutKeeps`), and a rebuilt scenario states its own mark of the schedule. One difference was an accident and is settled: the job's order lines (the den run's travel spells, a quest's bolt line) were on the outer loop's counters alone, so the station counted a trip called for one of those scrolls without them; they are the session's now, the station names the learn the trip was called for, and a trip that buys no scroll holds that learn's trigger (before: the rung's own next scroll was held and the trigger called the job's line again at once). The verdict is carried (E5d): where the trigger calls a trip (the counters' verdict, the restockable stop, the hour, the buff bot's lines, a lapsed line) what it decided is made once into the trip's order (`TripOrder`: the reason, every stock line with its held and wanted counts, the purse read, the sale estimate when one was made) and said (`autopilot fight: trip: the verdict the trip carries: ...`); the logistics station takes it, says where its own count at the fight's end differs and goes on it (a trip the trigger called is made on the trigger's reason though the count at the fight's end finds nothing due, where it was skipped as `no-trip-due` and called again; `trigger=` names the trigger's reason; a stop line no trip restocks still stops, a pack that cannot be counted is still no trip, and a station no trigger called goes by its own count as before); the town trip counts again at home, acts on that count and says where it differs from what the trip was called for (`trip: the verdict said <x>, at home <y>: <each difference>`, or `trip: the verdict stands at home: <x>`); after the visit the station says whether the reason was served (`trip: check after: ...`, a warning when it still stands). A frame of the fight that asks nothing, and a death, void a call no station took | stand-in vendor tests a caller; the sale verdict's shadow over a live trip; a quest buy paid from notes |
| E6 | The context object; the director's order; one caller of the level-up spend; steer orders as intents Status 2026-12-08: not started. | the default tests; a live cycle |
| E7 | Profiles hold facts only; the dead paths go; session.md brought up to date Status 2026-12-08: not started; its gate, the fresh climber's run, is not passed. | every ratchet at its floor; a fresh climber from creation to 80, unattended and cheat-free, on the engine |

## 6. Open, by name

- Decided and carried out by E3.1, `TODO(engine-guard-over-subfight)`: the vitals guard and the fight's own emergency both decided a heal in a quest's sub-fight (the Trip state: the layer and the guard are on, and the
  fight under them has its emergency and its drain rule). E3.0 wrote the evidence (`survival-shadow: guard-over-subfight: <station>: the vitals guard ...; the fight under it ...`, `AutopilotScenario.SubFightShadow.cs`) and what two deciders cost, read
  from the code: while the guard held, the fight was not stepped (no bolt, no target, no self-defence) and was not told of the hold, so its clocks ran through it and a cast in flight ended "late" into its measured seconds; each kept its own
  run of the heal (two hystereses, lines raised by two incoming rates); the guard's drain took health from a creature the fight tracks without its model being told; and no mana was kept for the way home (the fight's way out is armed from the
  outer loop's fight watch, the guard's reserve is a travel leg's). The choice taken: the guard stands down over a sub-fight as over a ground fight, and the sub-fight gets the ground fight's leave asks (section 5, the E3 row). It is a staging
  step toward the owner's rule (one layer above quests, walks, trips and fights; the fights move under it in stages), not the end state: it removes the second case, so `TODO(engine-survival-flip)` flips each decider once for the ground fight
  and the sub-fight together. What E3.1 leaves, by name: (1) the guard still acts above a station's fight that is not the mage's `FightScenario`, has neither its emergency nor its drain rule on (`--fight-emergency-floor 0` and
  `--fight-drain-under 0`), or has been asked to stop; in each the fight has no heal of its own, so the guard is the one healer, and E3.0's line still says so once a sub-fight. A fight with its emergency off and its
  drain rule on heals by the drain rule, so the guard stands down over it (`FightScenario.KeepsHerBars`); (2) the health floor's heal in place holds (does not step) the sub-fight while the keeper's pass runs, with no hostile in reach only, because a sub-fight cannot end and begin again as a ground fight does
  without failing its step: the fight's clocks run through that hold as they did through the guard's (given up after `SubFloorLaneSeconds` if the action lanes do not free); (3) a leave keeps the quest callable by the ground fight's rule, so the loop guard is the ground fight's too (no leave of a sub-fight or a ground fight is for mana: docs/autopilot-rules.md,
  "Staying alive"); the quest is called again once a leave from home, is not carried over a restart, and a quest
  task and the villa's fetch are begun again by their own callers; the layer's own no-mana leave and a death fail the quest for the run as before; (4) the retreat rule's `aside=` in a sub-fight is the sub-fight's own emergency set-aside, as in a ground fight.
- The supplies over a sub-fight (`AutopilotScenario.SubFightTripDue`): the counters' supply reasons (a stock line under its trip or stop line, the burden line, the pack's room) are asked on the ground fight's
  cadence and with its holds, the lull among them. A trip they call leaves the fight by the name `retreat:supplies`, counted nowhere, and the trip runs from home before the quest is called again from what she
  holds. The sale's schedule, the scrolls, the foci and the hour stay the rung's ground's. A role that casts nothing in the field cannot renew its lines between two kills, so its sub-fight asks for the buff bot's round too
  (`SubFightRoundDue`), by the ground fight's lines, and leaves for it the same way; for its own pass the station pauses the fight in place (`IStationSubFight.PauseFight`).
- `TODO(engine-survival-flip)`: the fight's deciders move under the layer one a slice, in the owner's order (D119), each by an option after a live gate read its site's `survival-shadow:` lines, then the old path goes:
  the mana loop and the stamina drain (site `mana-loop`), the drain rule and the heal (`drain`), the emergency (`emergency`), leaving and the one way-out line (`way-out`). The pairs of lines the two answer by today,
  which each flip settles for its question: heal, the fight's emergency line (floor 60%, safe 85%, margin 10%, raised by the recent hits) and its drain rule (50% to 75%) against the ladder's wait and back lines for
  health (50%, 80%); leave, the fight's way-out line in mana points (Lifestone Recall's need and one Drain Health Other I) and the retreat rule's derived health line against the ladder's leave lines (health 50%, mana
  15%); take mana, the mana loop's lines (`vitals`: a press worth half a bolt, bolts between, the stamina line at 80%) and the policy's floors against the mana that finishes her attackers, with the ladder's wait line
  for mana (25%) where that is not read. The rule holds none of: the bolt that kills the last attacker before a heal, the reserve a heal may not spend, the presses' least worth; each comes into the rule with its stage.
  The layer's attackers are the board's (heard within the quiet window, within 40 m, what may be attacked) and their health the one picture's, so a flip of a heal's pick wants `TODO(engine-health-flip)` and
  `TODO(engine-threat-flip)` read first. Since E3.1 a quest's sub-fight is the ground fight's case (the stand-down and the watch above), so each flip is made once and holds for both; E3.1 itself is a staging step and flipped nothing.
  The way out keeps no mana reserve (the owner, 2026-11-24, confirmed by M6 R4; docs/autopilot-rules.md, "The way out"; session.md section 112): no fight path refuses a bolt, a heal or a buff for the recall's mana, and none leaves a fight on a mana line; the `WayOutLine` type and its ratchet are gone (M6 F-0912). Two numbers of E3.1 are Lifestone's own and wait for that stage too: the health floor's hold over a sub-fight is given up after 6 s when the action lanes do not free
  (`SubFloorLaneSeconds`) and then starts no new hold for 30 s (`SurvivalAsideSeconds`, the layer's aside). Under R7 (F-0153) both are her settings file's values, `survival_hold_seconds` (1 to 60, default 6) and `survival_aside_seconds` (5 to 600, default 30), read from `AutopilotSettings` by the scenario; absent or bad reads the default.
  Stage 1 built, M6 16 Q6 (2026-11-18), behind `--fight-survival-mana` (`FightOptions.SurvivalMana`, default off): with it on, the mana loop's three rules (the fixed loop of another character, the climber's loop by the sum, her fills by the vitals policy and the upkeep's ask) hand the layer the reads they decided by (`SurvivalFight.ManaLoop`, `SurvivalManaLoop`: her bars, the bolt's most mana, the presses now, that fills and after the drain, the drain's give and mana and the fight's stamina source, the dying target, the attackers, the bolts owed, the rest's stamina line, the policy's facts and its two sources, and the ladder's vitals and policy lines) and `SurvivalRule.DecideFightMana` decides; the fight reads, guards and casts as before and says once a fight `survival-mana: the survival layer decides ...`. With the loop handed, `DecideFight` answers the mana by it and keeps E3.0's sum for the leave alone. Off, the fight decides by its own rule. Still the fight's and not this stage's: the reads (which creatures are asked for their stamina, the policy's facts, the fallback to the sum when they are not read), the gates before the reads (Mana Conversion trained or the mana over `mana_loop_under` for the fixed loop, the arena), the drain's pick (every creature of the ground in reach with a clear line, by appraisal or its kind's stamina as read, not the layer's own `FullestStamina` over the board's attackers: `TODO(engine-threat-flip)`), the presses after the loop in `BoltNeedsMana` (M6 7 AD's press before the bolt that would leave none, D27's pre-emptive transfer, the mana order's wait and drink), the pull's lines (`PolicyPullRule`), and the shadow's `mana-loop` site, which still compares E3.0's sum with the move. The live gate reads the fight's own `mana loop:` and `vitals policy:` lines against an off run before the default flips.
- `TODO(engine-hover-from-setup)`: whether "a bolt cannot reach it" follows from the body's collision shapes and the
  height a bolt is aimed at. Until proven against a creature learned live, the learned layer stands.
- Quest and travel fights use the session threat board to estimate incoming damage while making mana
  under fire. The travel watch still keeps the crossing's safety tally. Every quest kill and defence
  casts through the skirmish.
- `TODO(engine-fighters)`: the melee and archer paths under the engine, a later milestone.
- `TODO(engine-bestiary-awareness)`, `TODO(engine-bestiary-run)`: the awareness reader still answers the 74 pinned ranges
  or ACE's default, and the pace reader a ground profile's `pace`; the bestiary's record holds the world database's
  own range and Run skill beside them (E1d). Each reader moves in a slice of its own, with a `tools/fight-sim` note.
  The awareness reader's first step is in (E1f): the walker's creature feed reads both ranges
  (`Bestiary.AwarenessMetres`, `Bestiary.OwnAwarenessMetres`) and the session's `WalkAwareness` says which the walk
  keeps (`--walk-awareness`, default `own` since Q3: a range is only a cost on a route, never a wall, so the flip needed no walk to be re-proved; `pinned` stays an option). The sprint's live run reads
  the shadow's lines (the leg lines' `passed=` and `attackers=`, and the deaths and fight-backs on travel legs against
  the baseline); then the pins go (all 74 are rows of the table and state its value: the cattle's three since E1e). The shadow does
  not answer whether a route would have had another shape under the own range (that is a second plan); a creature
  disc is a cost and never fails a plan, so a route's verdict cannot change with the radius. The run-past rule reads
  no awareness range for its verdicts; the crossing's cost reads the ground profiles' `awareness_m`, which state the
  table's value for all 19 they state (`CreatureBehaviourTests`), so neither has a shadow.
- Closed by E1e, `TODO(engine-bestiary-cattle)`: the bestiary's tables took `weenie.type` 10 (Creature) only. They take
  type 15 (Cow) too now, 17 weenies with the Low B belt's three cattle among them: ACE builds a Cow as a Creature
  subclass that a generator places and a player can fight. The four other types ACE builds as a Creature subclass are
  left out, each with why in the generator's list (`tools/fight-sim/BestiaryRows.cs`, `AceIds.LeftOut`): Vendor (1,179
  weenies), CombatPet (259), Pet (29) and GamePiece (12). A type moves in by moving its number in that list.
- Closed by E1e, `TODO(engine-bestiary-heartbeat)`: a creature's three regeneration rates are vital points a heartbeat,
  and the behaviour table now holds the heartbeat's seconds (`heartbeat_interval`: the weenie's HeartbeatInterval, ACE's
  5 where it states none). The record gives each rate a second (`CreatureVitals.HealthPerSecond` and its two fellows;
  0 for a creature with no heartbeat). 139 of the 7,848 kinds state an interval that is not 5 s, from 1 s to 480 s. No
  caller reads the rates yet.
- `TODO(engine-bestiary-unknown-kind)`, `TODO(m6-creature-health)`: what the fight and the legs take of a weenie class the
  bestiary does not hold, or holds with no number, is named once a kind (a fight's first read; a leg's `LegKindRead`),
  never taken without a word (E1b in the fight, E1e outside it). With E1e every creature weenie of the tables has a
  maximum health and a Magic Defense, so the lines stand for a weenie that is no creature of the tables.
- `TODO(engine-sale-copies)`: every copy the stage named asks the verdict since E5c2 (the field's make-room rule, the trip trigger's sale estimate, the start-up audit's sale gate, the junk drop, the item mana drain's
  never-list). Still beside the verdict, in the order they go:
  - Closed by Q11: the town trip's old sale list (`SaleItemsBefore`, `IsKeptAside`, the pack-rule read `PackRule`), its guard in production (`SaleParityMode`, the `sale_parity` field, the `sale-parity:` error) and the tests' parity check. Five live trips agreed with no `differ` (the owner's gate, 2026-11-18). `SaleContext.OffersRefusedClasses` STAYS: dropping it would stop the trip offering a Bread or an Arrow, which ACE refuses and the second refusal drops (`NoteRefusal`), so Q11's own hard line (what the trip sells, drops and gives is unchanged) keeps it.
  - `ResupplyRun.SurplusDrinks` still asks `NotSellable` of a drink stack (the trip's own choice of the stacks it sells; the same four clauses as `SaleVerdict.Unsellable`).
  - `ResupplyRun.KeptBurden` (the load the wear pick reads as kept after a sale) asked the table's middle part alone (`PackRuleBook.Classify`), a seventh reader E5c2 found and did not move; Q10d moved it onto the verdict (`SaleVerdict.Of` over `ReadBook`), so an item the sale keeps (a noted one, a refused class, a kit stone, a rotation piece) is kept load too. It feeds only the wear pick's load stop.
  - Two limits of the verdict outside a trip, by name: a wearable not yet appraised reads as loot in the sale estimate (the trip appraises first); a drink stack the trip would split is surplus only by its whole stacks.
  Q11 took the `SaleDeciders` ratchet from 13 to 5: the verdict's one line, `SurplusDrinks`' `NotSellable` (its definition and its one call), and the fighters' two.
- Closed by E5e2, `TODO(engine-wear-differences)`: the six inputs the sites read differently are one answer each, built in one place (`S/Quartermaster/Wardrobe.cs`, whose summary names what each site read before). A site passes
  the ground, the SpellTable and, for the trip, where its score notes go.
- Closed by Q10c, `TODO(engine-wear-terms)` (below, the account of what it was): the terms are made by `Wardrobe.WithWearTerms` (`S/Quartermaster/Wardrobe.Terms.cs`); the trip asks it over its own read-only sale context and still publishes the judge; the worn restorer's wearable pick and the corpse plan's verdict ask `Wardrobe.JudgeWithTerms` (the session's sale context; the kept burden only on a ground with jumps, where it alone decides). A cantrip piece may now come off at those two sites, as it could at the trip, and only with the pick's reason in its line (`cantrips first: ...` or `beats what it displaces by more than the swap margin ...`); the guards of E5e2/E5e5 stand. The caster pick of the restore keeps its own judge. It was: a seventh difference E5e1's table did not hold. The wear pick's terms (`WearTerms`: her load, the rung's hitter and gate lines, the ground's Magic Defense) are made by the town trip alone
  (`ResupplyRun.WithWearTerms`) and published on the journey's facts (`JourneyFacts.WearJudge`, a side channel the `ContextSideChannels` ratchet counts); the loot step and the lore rule take that published judge. Until a trip has
  published one, and always in the worn restorer and the corpse plan's verdict, armour and jewellery are judged by the rule of before the wear pick (a useful cantrip of the list's names in a free slot; armour by `GearScore`).
  The terms move into the wardrobe in a slice of its own (they read the trip's kept burden and the pack layout); the guard above holds on both paths meanwhile.
- `TODO(engine-wear-bolt-chance)`: the caster score's bolt is the level her settings file's `plan_cast_chance` casts (`CasterTerms.OfLadder`) whatever the command line's `--buff-cast-chance`; the gear keeps read the fight's chance (E5e2).
- `TODO(engine-trip-floor-statements)`: the floor-only lines (D148) are stated to the session's counters by the job (the outer loop), and by a station or a fight where no job runs. Each still works them out from its own reading of
  the foci she holds: the outer loop by her name (the climber: War and Life), the fight from its kit, the stations from the pack as it stands. On every ground of the catalog the readings give one set (`TripDeskFloorDatTests`); a site
  whose set differs from the job's logs this name and the job's stands. One reading (the pack as it stands) for every site is a step of its own.
- `TODO(engine-trip-order-acts)`: the town trip acts on its own count at home, and that count is compared with the verdict the trip carries (E5d). Its plan is still the planner's: every line under its keep, the stop lines first, then the
  cheapest lift clear of a trip line, inside the trip's share of the purse; the line the trip was called for is not bought first, so on a short purse a trip called for one line can come back with that line still on its trip line. The
  check after says so by name (`WARNING: trip: check after: the verdict's reason still stands after the visit`). Q10 closed the order: the buy list's budget passes (`ResupplyPlanner.BuyList`, its `called` argument, the carried order's named line) lift the named line clear of its trip line before the cheapest-lift pass, after the stop lines, inside the same trip share; with no order carried, or a purse that covers every line, the list is as it was (the visit order is still the vendors' walk). A trip cut by her death leaves no order in hand (`TripDesk.Void` clears it with the called one); the audit's sale gate and the trigger's sale estimate ask the sale's own verdict since E5c2.
- `TODO(engine-trip-schedule-rebuild)`: the schedule's mark of the last trip (D96) is the scenario's count of its own buff cycles, so a scenario rebuilt on the same ground (a hand-back) counts from its own start, as before E5d. Whether the
  schedule should survive a rebuild is not decided.
- Q4 (done, closes `TODO(m6-bolt-element-caster-mod)`): the fight's line for a target counts the caster in her hands (`S/Mage/CasterWar.cs`: `CasterWar.Held`, read in `CastElement.BestOn` and so in the ground's answer
  `CastElement.OnGround` the wardrobe reads). The factor is one (`WarFactor`): the caster's elemental bonus on its own element (with the enchantments on it and her Spirit Drinker), a quest weapon's resistance cleaving, and the
  mastery bonus a caster that is tough to master lacks; the caster score's war term reads the same parts. A plain caster, none, or one not yet appraised (`TODO(m6-bolt-element-caster-unread)`, named in the ground's answer) is x1 on every line: the choice of before. By the simulator (level 82,
  `matchup --wield`): the Stinging Chittick (fire 0.65, acid 1) takes the fire line hardest with the Atlan wand (Ilservian's Flame 249.4 over Acid Stream VI 138.0) and the acid line with a plain Orb (145.1 over 111.1); the
  Gotrok Lithos (fire 0.25, electric 1) takes the lightning line with either. Open: `TODO(m6-caster-line-pair)`: the wardrobe picks the caster for the line the fight casts with the caster she holds, so a pair the held
  caster does not lead to (another caster whose own element beats the held one's line) is not found; the best pair of line and caster a ground is still one question for a slice of its own. The travel legs' bolt
  (`Journey/WarBoltPick.cs`) reads no caster (the same TODO).
- `TODO(m6-ground-kind-counts)`: an indoor profile holds no count of its target kinds, so where a ground's kinds take different lines hardest each kind counts once in the element's share (the Crater Caves); an outdoor
  ground's spawn mass is read. `TODO(m6-caster-cleave-under-vuln)`: the caster score counts a resistance cleaving whole; a target already under a larger vulnerability of that element (a profile's opener) takes that
  instead. `TODO(m6-caster-damage-linear)`: the score's damage term is linear in the bonus, which overstates a factor as large as a cleaving's; the pick reads the order alone.
- E5e3 (done, a live defect the owner saw: the fire line cast holding a piercing sceptre while her fire wand sat in her pack): the wear judge's element is the fight's own choice on the ground's creatures from her book (`S/Mage/CastElement.cs`, `Wardrobe.ElementOn`); the rung's label and the plan's family answer only where that is not known; a pick that reads no element while the fight there has a line is an error line, once a session (`TODO(m6-caster-element-blind)`); the caster score's war term is the whole factor ACE multiplies by (the elemental bonus, a resistance cleaving, less the mastery bonus of a caster that is tough to master), checked with `tools/fight-sim.ps1 matchup --wield`.
- E5e4 (done, a live defect: the fight's loot step took five worn pieces off and on twice in a dungeon and lit nothing, and the town trip's rewear did the same with six at home; ACE answered each of those sixteen wields
  that a skill of hers is too low for the piece's magic: her Missile Defense nine times, her Melee Defense six, her Arcane Lore once, the gloves at home). The cause: loot armour may carry an activation limit on a skill (`LootGenerationFactory_Magic.cs:177-203` @95ef426d), an appraisal carries that
  skill as PropertyInt 176 (`AppraiseInfo.cs:410-411`), and the judge looked for it in PropertyDataId 37, which no appraisal carries, so every such limit read as met. It is read now (`SelfEquipJudge.ActivationUnmet`),
  for every reader of it: the re-wield, the town trip's rewear, the wear pick, the lore spend. The read of "are this piece's spells on her" is one (`S/Mage/GearLight.cs` over `WearScore.LitOn`): ACE writes a worn
  piece's spell into her registry on a layer of its own with the piece as caster even under a stronger spell of hers (`EnchantmentManager.cs:134-203`), so a surpassed piece reads lit, for the re-wield and the wear
  pick alike, and no wear decision changed with that. The re-wield's check before (`GearLight.Relight`): a piece comes off only when ACE would activate it at a wield now, she could wield it back, and at least one
  spell it casts on her has nothing stronger standing in its category; a piece left on says which case applied, once a piece and case a run. The check after counts lit, lit under a stronger one, and nothing left to
  light as done. A piece a swap cannot put back on is named in an error line (`gear-left-off`) and put on again at every corpse until it is read worn. Open, by name:
  Closed since: the worn-mana watch's out-of-mana alarm promises no wear for a piece ACE's activation refuses (`WornManaWatch.Reading.Refused`), and both re-wields' check-after lines read the activation rule (`SelfEquipJudge.RewieldSpellsLine`, `TODO(engine-relight-watch-line)`).
- Closed by E5e5, `TODO(engine-great-cantrip-unlit)` (the owner's decision of 2026-11-18): a piece with a useful great cantrip she cannot activate is kept, never sold and never dropped, and it holds no worn slot against a
  piece whose magic works for her: she wears what works. The one question is two, each asked by name. "Is this a keeper" is `CantripRoom.IsUsefulGreatPiece`, unchanged, for every keep list (the sale, the make-room rule,
  the junk drop, the pack sorter, the villa's store list). "Does its great cantrip count for her on her body" is `S/Mage/GreatOnBody.cs` (`GearContext.GreatOn`): a keeper lit on her, or that ACE would light now, or
  that cannot light yet; E5e2's two guards and the pick's tie between two sides ask it of both pieces. "Never" is said only of a requirement on a skill she neither holds trained nor plans, or of another heritage
  (`GreatOnBody.NeverActivates`); her Arcane Lore, her level, a held or planned skill, an attribute, a vital and the item's mana are "not yet", kept worn or wanted as before (the lore spend's case). The answer is read at
  each ask. A worn "never" piece is judged on what it gives: the wear pick's terms already read a piece's spells only when they are on, and the rule of before the pick scores it on its armour with its spells off
  (`GearScore.Armour`) where an unmet activation scored it 0. What E5e5 left, by name: `TODO(engine-keeper-burden)`, closed by Q10d: the pick's burden term counted a piece taken off as sold unless it was attuned
  (`WearScore.Burden`), so a keeper taken off read as burden saved though it stays in her pack; `WearTerms.StaysInPack` (the trip's `StaysInPackWhenOff`, the verdict's keeps before the table) now says which stay; a worn piece's table rows (retained, value 0) are not asked. `TODO(engine-lore-never)`: a piece whose ItemDifficulty no rank of Arcane Lore can reach still reads "not yet"
  (the rank cap is the lore spend's read, `LoreSpend.Decide`; the judge holds no XpTable). Closed in E5e5's second commit, `TODO(engine-armour-rule-unmet-zero)`: `GearScore.Armour` scored
  any piece with an unmet requirement 0, so the rule of before the pick (the loot step's, for a corpse's finds worth a look, until a trip has published its pick) could take a worn piece behind a skill limit off for
  any find that scored above 0. An armour piece is scored on what it gives now: an unmet wield requirement still scores 0 (she cannot put it on), an unmet activation requirement leaves its spells off (no
  Impenetrability or body armour of its own, no cantrip counted; named in `GearScoreResult.SpellsOff`) and its armour level counted, and a piece lit on her keeps its spells. The same holds for a find: one whose
  spells cannot light is a candidate on its armour alone, as a plain piece of its armour is, where it scored 0; a find whose named cantrip cannot light is judged so first and kept for the review when its armour
  wins nothing (`SelfEquipJudge.JudgeWearable`). Who read the 0: the armour rule (both sides) and the attuned return pass (`GearReturn.Plan`, which now compares a held attuned piece and the worn pieces in its
  slot on their armour). The sale's `gear-loot`, the gear floor and the leather set read no score. The jewellery score is unchanged (its number is its cantrips, none with an unmet requirement).
  `TODO(engine-review-never)`: the pick keeps a piece for the review when its cantrips, were they on, would be worth more than the swap margin behind any unmet
  requirement, a "never" one too (`WearScore.Judge`), so a piece that is no keeper whose cantrip she can never light may be reviewed at every visit and never released to the sale.
- `TODO(engine-gear-return-unlit-guard)` (E5e6): the attuned return pass gives a held attuned piece back to its NPC, and a Give cannot be undone. Since E5e5 a worn piece whose activation she does not meet scores its
  armour, so it could mark a held attuned piece "outgrown"; before E5e5 it scored 0 and the same piece went back as "blocked" wherever that worn piece covered its parts. The guard (`GearReturn.Plan`, `gear-return-unlit`): when
  every worn piece that scores above the held piece has its spells off for her (`GearScoreResult.SpellsOff`), the piece is kept, neither outgrown nor blocked, and the trip says so once a piece a visit:
  `gear: return: '<attuned>' kept: the worn '<piece>' beats it only on armour, its magic is off for her (guard: gear-return-unlit)`; the pass's own `return: kept` line carries both scores, the requirement and the NPC and
  reward it would have gone to. A worn piece whose magic works for her, or that has none to be off, marks it outgrown as before, and a piece the guard kept is given by no later table of the same visit
  (`GearReturnPlan.Withheld`, `ResupplyStation.ReturnGuard.cs`). The guard stands until a live trip has shown its lines and the owner has seen what would have been given back. Not covered, and unchanged: a held attuned
  piece that scores at or above a worn piece with its spells off is still "blocked" by it and given back, as before E5e5.
- `TODO(engine-wield-sites)`: the wield sends still outside the wear service (E5e1; the `WieldSends` ratchet's rows): the recall home's rearm (`Fighter/RecallHome.cs`, tick-driven and shared with the fighters; its send is not one the ratchet's
  pattern counts) and the hunt's weapon swaps (`HuntScenario.cs`, 3), both the melee and archer paths' (section 2). The fighters' recharge swap and the build scenarios send through the wear service
  (`Wardrobe.Send` and `SendTakeOff`; the portal tie's caster through `Wardrobe.PutOn`). The tick-driven callers that take `Wardrobe.Send` keep their own wait and check after; they move onto the whole routine when their step can hold a coroutine.
- `TODO(engine-threat-flip)` (Q1, done for three: the vitals keeper's awake read, the fight's awake read and the harm-heal station's pre-check ask the board and their lanes `keeper-awake`, `fight-awake` and `heal-station` are gone; the pre-check keeps its watch for its log lines only; the board's `TiesToLast` keeps the later of two creatures at one distance, as their old scans did; Q2, done for four more: the outer loop's watch (`HostileWatch.InReach`), the travel leg's attackers present on a walk (`TravelLeg.Present`), the corpse leg's read (`DeathHandler.LegPresent`) and the retreat line's attackers (`AutopilotScenario.RetreatPresent`) ask the board with their own reach, window and count, and their lanes `outer-loop`, `travel-leg`, `death-corpse-leg` and `retreat` are gone; the one change of answer is an attack heard before the asker's watch was built, now known for its window; the watches stay for their other reads, so the `ThreatDetectors` ratchet is unchanged; Q2b, done for two more: the travel fight-back's pick (`TravelLeg.Attacker`, the skirmish's `NextAttacker` on a travel leg) and the travel lull test (`TravelLeg.OnHer`) ask the board with the leg's question, its skip and the later of two at one distance (`TiesToLast`), and their lanes `travel-fight-back` and `travel-leg-lull` are gone with the leg's shadow line; the same one change of answer; the leg's watch stays, so the ratchet is unchanged; Q3, done for the fight's presence reads: `AttackerNow` (loot-first, the loot's aggro rule, the gear swap's safe moment, the airborne landing line; the window of `DefendForgetSeconds`, 20 s) and `AttackerOn` (the rest's posture, mana under fire, the loot cut's cast wait, the idle watch, the survival layer's attacked read; the 10 s of `RebuffDriver.FightQuietSeconds`, or the forgetting bound when that is shorter) ask the board, every attack heard at any distance (`ThreatStanding.Attackers`, `Latest`: the creature heard last is the one named), the fight's killed and dropped sets as the `Skip` (the dropped set holds what its 30 s hold bound let go), and the lane `fight-defence` is gone with the old reads; the list stays for the counts and the pick, with its own lane `fight-attackers`: the list's living creatures against the board's count, report-only): the threat board is in shadow beside every detector the stage names (E2a: the outer loop's watch and
  the travel legs' attackers and lull; E2b: the twelve lanes of section 5's E2 row). The board holds who attacks her by creature, not by name
  (`S/Threat/ThreatBoard.cs`, `ThreatCreature`; the roster of kinds by name, `ThreatAttacker`, stays for what each kind did to her: its
  hits, its damage, a window and a kind's attack timing). A swing order that names her is an attack by the creature that sent it, at once
  (the strike's notice follows it by 0.13 to 0.15 s; ACE `Monster_Melee.cs`, the swing motion first and the strike after the attack
  frames); a damage, evasion or spell notice, which names a name alone, is resolved to one creature by the one rule
  `S/Threat/AttackerResolution.cs`: the swinger of that name within `SwingBlowSeconds`, else the nearest living creature of the name when
  it can have struck her (its kind's reach, `BlowReachOf`) or is the only one that bears the name, else none (a notice that names no
  creature is on the roster of kinds, the last-hit and last-attack clocks and the lull, and credits nobody). The fight's own list calls
  the same function (`FightScenario.NoteAttacker`), so the rule has one copy. A creature leaves the board when it dies, on its Dead
  motion, when it leaves the table, or in the asker's `Skip`; a query's window is its reader's own, and `ThreatStanding.Attackers`
  answers by creature for every lane that asks it. This closes the two causes the shadow report found for the fight's defence lane
  (F-1267, F-1268): the board counted the strike at its notice, one strike delay after the swing order the fight counts at once
  (class d), and after she killed the creature that hit her the board answered "attacking" for every living creature of its name,
  at any distance, until its window lapsed (class e). Still different, and each a named cause, not a fault: the fight's 30 s hold
  bound and its dropped set (an attacker she cannot cast at) reach the board as the asker's `Skip`, so the fight's presence reads answer
  as its list did; the "X casts Y on you" line counts as an attack for both (ACE writes a buff, and a creature's debuff, in the past tense,
  "X cast Y on you", `WorldObject_Magic.cs:466` @95ef426d, which neither counts; the present tense is its dispel, `:1429`, which both count). Still open, in this order: a live gate that
  reads the shadow's lines and counts (`pwsh -File tools\threat-shadow-report.ps1 -Log <finished logs> [-Json]` is its reader: per
  lane the asks that agreed and differed, the differing episodes and their seconds, and each episode's cause as class a to e, class d
  being the board saying none where the detector says one or more; it reads finished logs and writes nothing); then each detector
  asks the board in place of its own read, one a slice, the outer loop's watch first. What the fight asks the board is its presence (Q3,
  above) and its counts (`AttackersNow(session, clock)`, the answer's `Count` of the presence reads' query: the vitals policy's attackers for
  the heal spend, the mana loop's, the field wear's quiet read and the combine's safety read; a creature killed since the last pick, or
  quiet past the forgetting bound, is not counted, as the raw list counted it). The pick stays on the fight's own list because it is the
  fight's per-creature state, which the board has no query for (`DefenceStep`, `OnlyAttacker`, the hold bound, the struck proof, the walk and
  step). The report-only lane `fight-attackers` goes on comparing the list's living creatures against the board's count over the same window and skip.
  Three differences of answer came with Q3, each pinned by a test (`FightScenarioTests.PresenceOnBoard.cs`): an attack heard before the list
  began counts (the board is the session's); a creature that may not be attacked, or a player, is not counted; and ACE's line of a drain
  cast on her by a creature ("You lose N points of health due to X casting Y on you", `WorldObject_Magic.cs:844` @95ef426d) counts, where the list
  never took a line that starts with "You". A difference is expected, and is no fault, where: a watch was built after an attack (the board is the session's; a
  watch dies with its scenario, its leg or its pre-check); a detector has a parameter a board query has not (the pull rest's line
  test and hurt target; the death trip's path ahead, measured to the path and not to her; the quest steps' two reaches, 15 m for
  a bite and 40 m for a spell line, and the shot rule's drops; the buff refresh's window, which runs from the decision that saw
  the hit and hears a damage notice only); a detector keeps a creature by its guid (the fight's self-defence list keeps its own
  list for the counts and the pick and drops an attacker after its hold bound; its presence reads pass its drops and its kills to the board as the skip); a detector counts what the board does not (the guard counts the travel
  fight-back's target unheard, and a creature that may not be attacked). Not shadowed, by name: the fight's second watch (the
  target switch's `HostileWatch` of reach 0, read for a kind's hits a second: a rate, no question of who is near), the
  guard's incoming rate and its pick of the fullest creature (E2d: its comparison is the one function, `FullestPick`; its health read is the one picture's since Q5), the recharge station's two awake reads and the rest blocker's rule (awake reads of the
  keeper's kind, found by E2b), the travel legs' two other reads of the attackers present (the walk's line and the fight-back's
  end: the question the `travel-leg` lane compares), and the melee and archer paths. Each move lowers its file's ceiling in the
  `ThreatDetectors` ratchet. The three of those reads that took a creature where the server last reported it now take it where it is drawn, as
  the board does (E2b: the vitals keeper's awake read, the quest steps' nearest attacker, the death handler's path read; with
  them the rest blocker's rule behind the buff pass's lie-down and the pass's place, the quest kill's range test, and the
  count of attackers in the survival layer's leave line), so a move onto the board no longer changes their answer by the
  record read. The tour's seen target and its trophy carrier (`GroundTour.SeenTarget`, `Carrier`) take each creature where it is
  drawn too: the fight's and the death wait's look hand the tour the session's live positions (`IGroundTour.Look`). The quest
  steps' range test, their pick of a step's creature and the place their walk aims at (`QuestStepLeg.Distance`, `NearestLiving`,
  `WalkTo`), and the walker's arrival test at an object (`JourneyTravel`), take a creature where it stands and a placed thing where
  the server put it, by one rule (`LivePositions.PlaceOf`). Still on the server's report, by name: the melee and archer paths.
- `TODO(engine-health-flip)`: the one picture of a target's health is in shadow beside both models (E2d). Q5 (2026-11-18): the vitals guard's three reads
  (its drain pick, the losing race's attackers, a killing blow's health before) and the travel legs' two (the fight-back's published target, the skirmish's life
  strike, so also the quest steps' and the harm-heal station's life strike) ask the picture (`Vitals/PictureHealth.cs`), their five lanes are gone, and
  `KnownTargetHealth` carries the facts and answers only where the picture holds no maximum; each reader keeps its rounding, so on a state with none of the
  differences below the answer is the old one to the point (`PictureHealthTests`). Still open: the fight last (its model also carries the
  drain yield gate, the freshness rule and the health query, which are no part of a health and stay the fight's until E3). The ways the two models differ, each
  pinned as a state in `HealthModelsDifferTests`, so a difference there is expected and is no fault: whose line it is (the fight gives a damage line to the
  nearest living creature of its name; the guard to the fight-back's target alone, and its own trackings count no line); when the server's word holds her
  damage (the fight: a line within 0.3 s after it; the guard: all she dealt before its first read of it, and an equal share sent again is no new word to it);
  what dies with its owner (a fight's model, a leg's tracking, the guard's own with its scenario); the maximum (the fight: its ground's row, one creature's
  appraisal for its whole class, the bestiary; the guard: its ground's row, the facts; neither takes a creature's own appraisal for that creature alone, though
  the server's share is of the creature's own maximum, `Player_Vitals.cs:171` and `WorldObject.cs:610-618` @95ef426d); regeneration (neither counts it:
  `TODO(m6-creature-regen)`; the picture does); what a creature never told reads (the fight: unknown, which its readers take as unhurt; the guard: its
  maximum); the least a standing creature reads (the fight 0, the guard 1). Two reads stood on neither model: the travel legs' life strike (the object
  table's share of the bestiary's maximum, none of her damage counted; the picture's since Q5) and the quest steps' (`QuestStepLeg.HealthPoints`:
  the same shape over the facts' maximum; no lane yet, still its own).
- Closed, `TODO(engine-health-attribution)`: a damage line names its creature by name alone. The skirmish (every host: the travel leg, the quest steps, the harm-heal station) tells the picture the creature its cast is
  at (`HealthPicture.Aim`, released after the bolt's wait, lapsing after `AimHoldSeconds`, or at that creature's death), and a line naming that creature's name while the aim holds is its own. The fight names each war line's
  creature for the picture by its ledger of casts in flight (`IDealtLines`, `FightScenario.InFlight.cs`: the oldest cast of the line's spell at a creature of that name still owed a projectile, else the creature it casts
  at), the same answer its own model takes, so two creatures of one name near her in a fight no longer trade damage in the picture. A ring in flight, or a line neither names, goes to the nearest living creature of that
  name where the client draws it.
- `TODO(engine-fullest-gather)`: the fullest pick's comparison is one (E2d); who is offered to it is still each site's own loop, because at each site the
  reach and the exclusions gate a side effect that must not move while the site decides: the fight's emergency and drain rule count the kinds that let no
  drain through inside the cast's range, read each candidate's health (which seeds the fight's model) and test the line best first, the next best when it is
  blocked, over at most its cap of candidates; the mana loop's stamina source asks each candidate's appraisal inside the range (a send) and tests the line as
  it meets a creature that beats the best so far; the vitals guard offers the ground's targets, the fight-back's target and every creature heard attacking
  her, and makes a tracking of each inside the watch's reach at first sight; the ring gathers what the ring will hit. The candidate sets differ too: a
  creature heard attacking her that is off the ground's list is the guard's candidate and the emergency's only as the fight's own target; a creature set
  aside for stamina drains is still the emergency's. One gather with the reach, the exclusions and the line order as parameters comes with E3 (the emergency pick under the survival
  layer), once the health each offers is the one picture's. The travel legs' dance under fire holds no pick of a fullest creature (its attacker is the
  fight-back's pick, the `travel-fight-back` lane of E2b).
  E3.0: the board lists who counts for a question (`ThreatBoard.Gather`), and the layer's two picks are over that list (`SurvivalRule.FullestHealth`, `FullestStamina`); no site reads it to decide yet.
- `TODO(engine-threat-lull)`: a lull has one definition on the board (`ThreatBoard.Lull`: no hit from anyone inside the window, the
  last one named). The outer loop asks it through `HostileWatch.Lull` (its 10 s window): the trip's wait, the keeper's fight-back
  start and end, the urgent trip read, the task fight-back's start, the survival layer's "attacked" and the start-up audit's
  attacked or in-reach (session.md section 111). The ends of a ground fight that take her off the ground ask it too (the
  move-on, the trial, the kill task, the errand, the finish work, the vitae burn, an order that leaves), each through one
  `LullWait`. Still asking until she is clear (`HostileWatch.InReach`: no hit within 10 s and no target creature within 20 m),
  stricter than the lull: the stop and an ordered hunt's end (120 s at most), whose way home stands the keeper's fight-back
  down, and what keeps her where she stands (the pass, the bolt cap, an in-place order, the safe points). The fight's buff refresh waits for no damage notice (a creature's
  spell is none to it) within 10 s of the decision that saw it and no target within the refresh's reach; the travel legs for no
  creature heard attacking, landed or not, within 10 s that stands alive within 40 m. Which of them take the one definition is
  decided with the flip.
- `TODO(engine-headless-climb-live)`: the headless level up run (E0b: `HeadlessClimbScenario` under `--scenario=autopilot
  --autopilot-job=level-up`) is proved over the tests' scripted world only. Its real parts (the keeper, the runner host,
  the catalog's stations for each rung's ground) have never run against a server; it enters the ladder's character, so
  it is never run beside a live climb on that character.
- `TODO(engine-headless-menu-input)`: the headless climb gives the dial no menu input, so a quest task is judged by the
  scenario's own checks alone.
- `TODO(engine-climb-replay)`: the offline climb's stations are scripted (no walk between the grounds, no real fight,
  pass or trip). A recorded climb replayed through real stations is what the later stages' shadows need; E0b gives
  them the seam and the headless dial, not the recording.
- Closed by E5c2, `TODO(engine-perf-trip-shadow)`: the trip trigger's sale shadow went with the estimate's own list. The estimate is the rule book's answer now, so what the shadow cost beside it is the estimate's own cost
  where it is worked out afresh (a stamp changed, with a want the coin cannot pay): 435 microseconds and 163,264 bytes, and 0.13 microseconds and nothing allocated on a check that reads its cache (section 7).
- `TODO(engine-perf-room-verdict)`: the make-room rule's sell loot is the rule book's verdict since E5c2, and it decides the corpse plan, so it is asked on the plan's frame: 439 microseconds and 193,656 bytes for the room
  read of a pack of 100, where Eperf had brought that frame to 178 microseconds by asking the report-only shadow on the frames after (section 7). The shadow could wait because it decided nothing; the decision cannot. If
  the frame matters at two plans a minute, the part to keep between plans is the context (its scroll rule, her book's burns), which costs most of it; not done, and no decision would move.
- `TODO(engine-perf-detector-walks)`: each detector's own read still walks the whole object table (the outer loop's watch: 5 microseconds a frame in section 7's room; its `Living` is one walk for every hit of its ring
  when the guard reads the living's share). They go as each detector asks the board (`TODO(engine-threat-flip)`), which walks the creatures only.
- `TODO(engine-perf-outer-step)`: the outer loop's whole step is not measured (no rig drives `AutopilotScenario` through a real fight offline: `TODO(engine-climb-replay)`), nor are the host's cost of a log line, the
  bestiary's first use (once a process) and the heap its records hold. The soak line's `frames=` and `frame_mean_ms=` (section 7) are the live measure of the whole.

## 7. What it costs a frame (Eperf, 2026-11-18)

The live evidence was the soak line's worst frame of each minute, whose median over a run read 33.5 ms before item 16 and 43 to 48 ms with it, over three runs of 217, 36 and 29 minutes. Each suspect was measured
offline: `EngineFrameCostTests` (`Tier=Timing`; run it alone with `--filter "FullyQualifiedName~EngineFrameCost" --logger "console;verbosity=detailed"` and read the tables in its output). One call of each on a state like
the climber's in a dungeon: a room of 237 objects with 30 creatures, 5 heard attacking her, bodies drawn; a main pack of 100 items with the SpellTable's spells and a book of 600; and every step of a scripted fight timed
alone. A Debug build, as the game runs. Medians of three runs; quiet runs agreed within 5 percent, and runs beside another build read up to 2.4 times as much on the rows that allocate.

| What | Before | After | How often |
| --- | --- | --- | --- |
| All thirteen threat lanes asked in one frame | 80.5 us, 88 bytes | 62.4 us, 88 bytes | a frame at most (each lane once a frame, at its owner's ask) |
| The outer loop's watch with its lane, a quiet room (the watch alone: 5.0 us) | 10.0 us | 8.0 us | a frame |
| The frame that plans a corpse: the room read (173 us, 99,896 bytes before item 16) | 561 us, 262,320 bytes | 178 us, 99,896 bytes | a corpse plan |
| The frames after a corpse plan: the sale shadow's asks | none | 80, 257, then 42 to 63 us twice; 162,672 bytes in all | four frames a corpse plan |
| The trip trigger's sale estimate worked out afresh, with its shadow (17 us, 0 bytes without) | 494 us, 162,416 bytes | unchanged | a pack change seen by the counters, on two grounds |
| Since E5c2 (the make-room rule and the estimate ask the verdict; the shadow is gone): the frame that plans a corpse | | 439 us, 193,656 bytes (the gear keeps 77 us, the sell loot by the verdict 341 us); no frame after it | a corpse plan |
| Since E5c2: the trip trigger's sale estimate worked out afresh; read from its cache | | 435 us, 163,264 bytes; 0.13 us, 0 bytes | a stamp change with a want the coin cannot pay; a check a second |
| The walker's creature feed, one fill of 30 creatures (the awareness shadow: 0.09 us a creature) | 11 us | unchanged | every 0.5 s of a walk |
| One bestiary read; one live position read | 0.03 us; 0.14 us | unchanged | at a reader's ask |
| A decision of the fight (the mean rolled cost of a cast, 319 us a call, asked for every candidate) | 4.6 to 5.2 ms | not among the slowest steps; a mean asked again 0.02 us, and nothing allocated kept or worked out | a cast |
| A whole step of the scripted fight: median, 99th percentile | 19.6 us, 2,289 us | 14 to 19 us, 109 to 130 us | a frame (the scripted world answers a cast in 0.02 s, so its fight decides far more often than a live one) |

What was changed, each with the same measurement before and after and no decision moved:

- **The mean rolled cost of a cast is worked out once** (`ManaConversionModel.ExpectedCost`). Not item 16's: it was the measurement's largest number, every decision's frame. The mean is a pure function of the base mana, the
  power and the skill and is kept by them, in two arrays made with the model, so it allocates nothing; the scripted fight logs the same 9,692 lines before and after.
- **The fight's sale shadow asked later** (`SaleShadow.Later`): the plan's frame handed the copy's answers over and the rule book was asked on the frames after, 25 items a frame; the same items, lines and counts.
  E5c2 removed the shadow with the copy it stood beside (the make-room rule asks the verdict itself), and its later asks with it; the two rows "since E5c2" are the same measurement on what stands, medians of three
  runs alone at lowered priority (`TODO(engine-perf-room-verdict)`).
- **The threat board walks the table's creatures**, a list drawn again when the table says its objects changed (`WorldObjectTable.Version`). A creature's place is still read at every ask: a drawn body moves with no event
  the board hears, so no key could rule a stale place out.
- **Nothing was stated every step that needs stating on change only**: the wardrobe's cast chance is stated once a session's read model (one reference compare a step), the shadows are made once a scenario.

What the measurement says of the live number: item 16's code adds under 0.1 ms to a frame and added under 0.4 ms to the frame that plans a corpse in this room and pack; a worst frame 10 ms longer is not in it. The three
runs differ in length and in what ran beside them, and their one number is each minute's single worst frame. The soak line now ends with `frames=` and `frame_mean_ms=` (the minute's frame count and mean frame, exact;
`frame_p99_ms`, `over_50`, `gen0` to `gen2` and `gc_pause_ms` were on it already), so the next two runs are compared by the mean and the 99th percentile over equal stretches of the same activity.

### The long frame of a minute (Eperf2, 2026-11-18)

The same number read worse on the next live run: the median of each minute's worst frame was 33.5 ms before item 16, 42.8 ms on the run with E1d to E2a and 70.1 ms on the run that added E2b and E5e1, with the 99th
percentile, the collections and the collector's pause unchanged. The three logs were read for what the worst minutes hold (the soak lines, the slow-frame lines, and every line stamped inside a slow frame's interval).

| Stretch, minutes inside the dungeon | Minutes | Median of the minute's worst frame | Frames over 50 ms a minute | Minutes with none |
| --- | --- | --- | --- | --- |
| Before item 16 | 177 | 30.6 ms | 0.76 | 71 % |
| E1d to E2a | 23 | 33.8 ms | 0.61 | 73 % |
| Plus E2b and E5e1, before its town trip | 50 | 44.1 ms | 0.82 | 56 % |
| The same run and build, after the trip (00:59 to 01:30 UTC) | 32 | 119.2 ms | 3.78 | 15 % |

What the logs say:

- **The growth is one stretch of one run.** The third run's first 50 minutes are the first two runs' rate of long frames; its last 32 minutes, the same process and build, have four and a half times as many.
- **The long frames were waited, not worked.** Of the 127 slow-frame lines of that stretch, 107 had a process CPU time of at most 35 percent of the frame (every thread's; often 0 or one 16 ms step in a frame of 150 to
  750 ms) and none had 80 percent or more. No slow frame of the three runs held a collection pause of note or a pipeline compile, and the viewport's measured render time was a few milliseconds in each.
- **The wait is at no one place.** 37 of the 127 have no log line inside the frame. Where a frame holds a burst, its lines are 10 to 25 ms apart where the same burst is written inside 2 ms on a quiet frame.
- **One place is known, and it is the report's own.** Over the three logs whole, a slow frame whose wait was inside the player's own step (309 ms once, with nothing logged in it) was always the frame right after
  another slow frame: 21 of 33 such frames on the first run, 1 of 3 on the second, 9 of 34 on the third, and none of the 396 slow frames that did not follow one. That step begins by writing the slow-frame line, a
  warning, which flushes the log file; the frame after a long one also steps the bodies through the gap. Which of the two waits is what `log_ms` and `player_ms` on the new line say.
- **No line predicts it.** Of every candidate (a cycle line, a corpse plan, a `threat-shadow:` or `sale-shadow:` line, a re-wield pass, an appraisal, a rest, a decision, a respawn, a cull, the panel) at least 92
  percent of the occurrences fall outside every slow frame. The minutes after the trip with no long frame have the same kills and log volume as the ones with ten.
- **The server waited too.** A health ask answered outside every slow frame of the client took over 60 ms 0.3 percent of the time on the first run, 1.6 percent before the third run's trip and 3.2 percent after it
  (the 99th percentile 36, 85 and 169 ms), and the server is another process with none of this code.
- **The town trip's long frames are worked, and known**: a leg's first plan (576 ms once, between two lines of the journey runner) and the station's stock plan (241 ms, 135 lines in one frame). They are not this
  stretch and not item 16's.

So no one cause in the game explains 33 to 70, and none in item 16: the stretch is the game thread, and the server beside it, not being run. The logs cannot say by what (the builds and tests of the slices at work
on the same machine through those 32 minutes are the candidate; the logs hold no measure of the machine, and one short build of this slice's fell in quiet seconds of the run's last minutes, so one build alone
does not do it). The host now says it: a frame over 50 ms writes `[play] long frame ...` ([session.md](session.md) section 44) with the time of each of the host's top-level calls, the draw, the engine after it
and the rest, the logger's share, the game thread's own CPU time and the machine's busy share. On the next run a long frame whose `main_cpu_ms` is small beside a `machine_busy_pct` near 100 is the machine's; one
with the machine idle is a wait of the game's own, and its phase names where. The slice's offline run of the play checks, beside other work on the machine, already wrote one of the first kind: a frame of
73.7 ms with `main_cpu_ms=0 process_cpu_ms=0 machine_busy_pct=100` and 70.2 ms outside every timed call and the draw.

## 8. Questions answered in more than one place (2026-12-08)

An audit of the player's decisions, in ten families (trips and shopping, fight or walk on, target and give-up, spell
and bolt, rest, mana and heals, travel and recall, buffs, gear and sale, quests and errands, retreat and stop), found
where one question is answered in more than one place:

- **a copy of a rule:** the same rule written twice, with constants that mean the same thing;
- **split askers:** one verdict asked from several places, each under its own conditions, which leaves states in which
  no one asks (the shape of the way out's coin hole, closed by `KitReading.HeldForCoin`);
- **a promise:** a log line that names a step no code takes.

Each finding that held against the code is a concern of the ratchet test (section 3). Its lines that decide outside the
owner are counted; where the harm is in the asking, the lines that ask its verdict are counted too: the asks, the
`.asks` rows of `engine-ratchets.json`, held by `No_file_asks_a_concern_more_often_than_its_ceiling`. A fold turns
a deciding line into an ask of the owner, so a concern's asks may rise by what its deciders fall; the two together
never rise (`The_ceilings_only_go_down`). The sites, the conditions, the constants, the disagreements and the harm seen
live are in the audit's record, `cache/audit/duplicate-decisions-2026-12-08.md` (untracked, on the machine that ran it).

Stage `D146`: the fold belongs to the plan "one rating, one fight, one walk" (m6-plan.md D146). Stage `A`: no item
yet. Each fold is its own item, with a Dora run as its proof.

| Concern | The question answered twice | Decides / asks at writing | The one owner | Stage |
| --- | --- | --- | --- | --- |
| WayOutPotionKeep | the Mana Potion's count was read again by the start buy, the pack budget and the fight's drink keep; one rule now, `ManaPotionRule` (M6 D154) | 6 in 5 / 21 in 10 | ManaPotionRule, LogisticsCounters (ApplyPotionLine) | A |
| WayOutTripAsk | the way out from home keeps its own coin and fight clocks beside the counters' trip verdict | 5 in 2 / 5 in 4 | the counters' verdict, asked once by TripBeforeWayOut | A |
| TripLoopKills | the trip loop's hold was set and read against the cycle tally, which EndCycle resets between them; every set and read now takes the run's kills (`AutopilotScenario.TripLoopKills`: the cycles ended, the open cycle's tally, the running fight's) | 0 (was 2 in 1) | TripLoopGuard, fed `TripLoopKills` | A |
| TaperLines | the owner's Prismatic Taper keep, trip and stop figures are typed again in AutoKit and read from there by AutoGround | 0 | TaperRuling (SelfBuffCutover.cs) | A |
| LearnPlanInputs | four callers build the learn plan's inputs each their own way | 1 in 1 (LadderPlan.LearnNeeds; was 4 in 4) | LogisticsCounters.LearnDue | A |
| SuspendedLines | the pack budget and the every-spell plan restate which drink lines are suspended while drinks are ditched | 3 in 2 | LogisticsCounters.IsSuspended | A |
| FightBackCaps | four walks each type how many times she may turn and fight | 2 in 2 (`Skirmish.cs`; was 4 in 4), every host asking `Skirmish.FightBackCap`; her settings file's `fight_back_cap` makes them one (F-0325, `none` by default) | one fight-back rule shared by the walk and the fight | D146 |
| FightBackSeconds | four walks each type how long a fight-back may last | 2 in 2 | `Skirmish.FightBackSeconds` for every walk's fight-back; the task's 45 s and the death trip's 120 s are other bounds | D146 |
| OnHerWindows | the walks each type how long and how near an attacker counts as on her | 4 in 4 (`HostileReach.HeardSeconds` owns the 10 s window, and the hunt's `DefendHeardSeconds` reads it) | one attacker-on-her reading shared by the walk and the fight | D146 |
| WalkStopChains | three walks each build their own chain of whether an attacker stops the walk | 6 in 3 / 11 in 6 | one walk-stop chain (RunPast.Judge) asked by every walk | D146 |
| TargetPicks | the fights each pick their own target (the fight, the skirmish's host, the quest step, the travel leg) | 14 in 10 | one target pick, asked by every fight | D146 |
| RunnerSetups | the walk runner was set up by hand in six places, and the old RouteDriver beside it in six more | 9 in 9 (was 12 in 12: the four live sites, the headless and the game's fight walks, the headless body and the Godot journey host, ask `WalkRunnerOptions.Live`, its one set-up; the two offline rigs differ on purpose and stay) | one runner set-up (T1), no RouteDriver (T1c) | D146 |
| LaneHostile | a creature in her lane is judged by the lane and again by the leg's own npc-in-lane stop | 1 in 1 / 3 in 3 | Lane's blocker reading, asked by each leg | D146 |
| QuestWalkHold | the quest walk's hold drops its target by a distance test beside SeenTarget | 1 in 1 / 4 in 4 | QuestStepLeg.SeenTarget | D146 |
| WastedBoltCount | the wall block and the quest fight each count wasted bolts against WallHitsBeforeBlock | 0 (the quest fight's `_noHurt` went in 2eb6060fc; the wall stay's count is her settings file's `wall_hits`, 3 by default) | ShotLedger's wasted-bolt count; the wall stay's count is of spots tried for a line, not bolts | D146 |
| GiveUpSeconds | how long a given-up target stays out of the pick is typed where the wall block is | 0 | ShotLedger's give-up window (`ShotLedger.DropSeconds`) | D146 |
| GiveUpReads | whether a given-up target is still out of the pick is stored and read in several ways | 9 in 6 / 13 in 8 | ShotLedger.Holds (ShotDropHolds) | D146 |
| BlockedShotAnswer | each fight answers a Blocked shot check its own way | 1 in 1 / 4 in 4. `Skirmish.Blocked` reads the verdict. Each fight can seek a clear spot up to twice before giving up the shot. | Skirmish.Line.AnswerNoLine | D146 |
| NoBoltBooking | a cast that ended with no bolt is booked or not by each fight on its own | 1 in 1 / 1 in 1 | `ShotLedger.NoteNoBolt`, on the one ledger a leg | D146 |
| LifeMagicTakeover | when life magic takes over from blocked bolts is decided apart in the quest fight and the main fight | 4 in 3 / 2 in 2 | one life-magic takeover rule fed by the wasted-bolt count | D146 |
| DrainLineTest | the drain's target is tested for a clear line at several places of the drain | 1 in 1 | the drain pick, testing the line once | A |
| DrainGathers | the drain gathers its fullest-stamina candidates beside FullestPick | 1 in 1 / 5 in 4: the three copies are one, `StaminaDrainSource` in FightScenario.ManaLoop.cs, still beside the owner | Threat.FullestPick | A |
| LeftReleaseOnAttack | two fights each release a left-alone creature that attacks again | 0 / 2 in 2. `LeftRelease` checks the last attack time, uses counts to break same-frame ties and narrows by facing when possible. | one release rule for left-alone attackers (`LeftRelease`) | D146 |
| BoltSecondsPrice | the seconds one bolt costs are priced in several places | 1 in 1: the owner's own line (`CastCycleMeter.BoltSeedAt`) | the cast cycle's bolt seconds | A |
| FightChanceCopies | the cast chance a plan needs is read or typed again in many places | 6 in 3 (was 19 in 15) | the ladder's PlanCastChance, handed to the plan rules by LadderPlan and her settings file's `plan_cast_chance` (F-1126), which AutoKit and the wardrobe now read too; the den's 0.9 (BuffOptions.DefaultCastChance) is the den job's own | A |
| BoltLevelChoice | the bolt level she casts is chosen by a chance test in many places | 2 in 1: the owner's own lines (`WarBoltPick.Reaches`, and `Choose`'s lowest-power answer) / 9 in 7: the fight's copies (FightScenario.Element, .WarPick, .cs), the generator (AutoGround, AutoKit), BoltElement and CasterKeep ask `TopLevel` and `Reaches` with their own bars and caps (F-1131) | WarBoltPick, the one bolt-level choice | D146 |
| FightBackElement | the fight-back's bolt element is chosen by BoltElement beside CastElement | 1 in 1: CastElement's own line / 7 in 6: AutoKit's note and the road's pick ask the skill-explicit `CastElement.BestOn` and `LinesOn` | CastElement | D146 |
| HarmOtherLevel | the Harm Other level is picked by index into VitalsMeans in two places | 0 in 0 / 0 in 0. LifeStrike and FightDrain both use `WarBoltPick.TopHarmOther` and `WarBoltPick.ComponentFloor`. | the bolt pick's level rule | D146 |
| DrainSpellIds | the drain spells' ids are typed in many files | 2 in 1 | DrainPicker | A |
| ComponentsHeld | whether she holds a cast's components is read in several ways | 5 in 1 | one components-held reading | A |
| DrainHealLine | when a drain heals her is decided by the drain beside the heal pick | 1 in 1 / 4 in 3 | HealPick (the drain's heal line) | A |
| HealOnToLines | the health she heals on to is read from the lines in three places | 0 in 0 / 4 in 3 | VitalsLine's heal-on-to line | A |
| PolicyRevitalize | the fight answers the policy's stamina steps its own way | 2 in 1 (the owner's own cases) / 2 in 2 (the fight, the keeper) | VitalsPolicy's stamina step | A |
| RecallMana | the mana a recall needs is priced in several places | 3 in 1 / 7 in 3 | ManaWayOut.RecallNeed | A |
| RecallStationMana | the travel stations type a 20 percent mana floor for a recall | 0 in 0 / 7 in 7 | ManaWayOut.RecallNeed | A |
| DrinkWaits | how long she waits for a drink to land is typed in six places | 4 in 1 (the owner's four waits, which differ: the owner) / 7 in 7 (the recall station's wait, once a typed 6 s, asks `DrinkWaits.Seconds(DrinkWait.ManaAnswer)`) | DrinkWaits.Seconds | A |
| DrinkBounds | how many drinks a stand may take is typed twice | 1 in 1 / 2 in 2 | DrinkWaits.ManaDrinksBound | A |
| WalkManaStop | the walk's mana stop is read from two names | 0 in 0 / 2 in 2 | VitalsLine's mana line | A |
| RegenRates | her regeneration rates are typed once in VitalsPolicy; PullRestRule.SeedManaPerSecond is VitalsPolicy.ManaAtOne under Mana Renewal Self II (1.25), a derived seed and a different fact, so it stays | 2 in 2 | VitalsPolicy's regen rates | A |
| FightRest | the fight rests and waits for mana without asking RestPolicy, under a 300 s cap beside the pull rest's 600 s | 2 in 2 / 4 in 4 | RestPolicy, asked by the fight's mana order, with one rest cap | A |
| DeathHealthLines | the death handler keeps its own health lines beside the guard's emergency line and the losing race | 5 in 2 / 5 in 3 | the survival layer's health lines, read by the death handler | A |
| RecallFizzleCap | how many fizzles a recall may take is set by two stations beside RecallCastRules | 1 in 1 (was 2 in 2): the script legs' cap of 3 for every spell but Lifestone Recall (the ties and a Primary Portal Recall still take it) / 2 in 2: every Lifestone Recall cast, the recall station's and every leg's, asks `RecallCastRules` | ManaWayOut.RecallCastRules | A |
| RecallCastable | whether she can cast a recall now is read beside RecallReadiness | 3 in 3 / 12 in 12 | RecallReadiness.Of | A |
| RecallRefusals | the server's recall refusals are matched by their codes in many places | 7 in 1: the owner's code and text readings / 14 in 8 (was 17 in 8: the tie's reading is `JourneyFacts.NoteRecallRefused`, one ask for five) | RecallRefusal, the one reading of a recall refusal (Fighter/RecallRefusal.cs) | A |
| TieLost | her lifestone tie was marked lost in five places, two beside a teleport check and one by the refusal's text | 1 in 1: the owner's own line / 4 in 3 | `JourneyFacts.NoteRecallRefused`, the one reading (the refusal's code, no teleport since the cast), asked by the den run, the journey travel, the rung change, the retreat and the recall home | A |
| HomeRead | whether she stands at home is read from the start place in two places | 2 in 2 | the place classifier | A |
| RouteInputs | four callers build the route's inputs each their own way | 4 in 4 | one route-input builder | A |
| WayHomeChoice | the way home is chosen by WayHomeRule beside the travel rule | 2 in 2 / 3 in 3 | AutopilotTravelRule.Home | A |
| PortalHandOver | when the walk hands a portal approach to the server is decided in several places | 7 in 3 / 2 in 2 | one portal hand-over rule | A |
| MoveToStall | when the server's walk counts as stalled is typed once (the hop asks PlayerMovementController.ServerMoveToNoProgressSeconds and ServerMoveToProgressMetres) | 2 in 1 | one stall rule for the server's walk | A |
| PortalReach | how far a portal is reached from is typed once (the hop asks JourneyRunLeg.KeepOffReachMetres) | 1 in 1 | one portal reach | A |
| RunSpeeds | her run speed is typed in several places: the run-or-walk threshold (4.0, now one: the Game's frame check asks RouteWalk.RunningMetresPerSecond), the tour's default (10.4, BSD Mage's) and the wayfinder's assumed pace (4.8, Quickness 10 and Run 15) are different facts that disagree and stay | 3 in 3 | the run-speed reading | A |
| TownTripInputs | the town trip's input is built only in TownNetworkTrip.InputOf (the resupply's trips pass `fromBody: false`) | 3 in 1 | TownNetworkTrip.InputOf | A |
| HomePassStands | whether a home buff pass stands is decided beside RunPassStands | 7 in 5 / 3 in 1 | RunPassStands | A |
| StartMarginFallback | the buff start margin's fallback was typed in seven places; BuffOptions.StartPassMarginSeconds is the one reading | 1 in 1: the owner's own fallback | one start-margin reading | A |
| RebuffMargins | the rebuff margin is read or passed in several places | 2 in 2 (was 6 in 6): the two `RequestBuffRefresh` signatures that pass the run's margin on; the hand-over's age, the burn plan, the caster swap's aura check and the scroll's passes read `BuffOptions.RebuffMarginSeconds` of the run (`JourneyFacts.Buff` for the stations) | one rebuff margin | A |
| BotStopTries | three places count tries at the buff bot (the home stop, the trip's stop and the death's rebuff) against her settings file's tries before she moves on (`OwnerFigures.TriesBeforeMovingOn`; `BuffBotRule.StopTries` is gone) | 3 in 3 / 8 in 2 | the buff bot's stop-try count | A |
| BuffChanceCopy | the buff chance is typed beside the plan's cast chance | 0 (was 1 in 1) | the ladder's cast chance (EverySpellInput reads it by default) | A |
| BookTopLevel | the top spell level is typed once (EverySpellPlan asks BuffReach.BookTop) | 1 in 1 | one top spell level | A |
| BotHour | the buff bot's hour is typed once (BuffBotRule.HourSeconds; the fee asks it, and so does the fresh line: the hour less the run's re-buff margin, `BuffBotRule.FreshSecondsFor`) | 1 in 1: the owner's hour (was 2: its fresh line, 3300, was typed by hand) | one bot-buff duration | A |
| BuffVitalsGate | the vitals a buff pass needs are typed in three places | 3 in 1 (was 3 in 2): the owner's own figures (`FighterBuffGate`), read by the fighter's buff station (mana 50) and the buff scenario's precondition (stamina 80, mana 30; it binds for a run with no station) | one buff vitals gate | A |
| ErrandLineDue | the errand restates when a buff line is due | 1 in 1 | the buff line's due test | A |
| PassLineCount | how many lines a pass has left is counted in several places | 4 in 2 (`ArmourBuffLedger.LeftAtLimit` holds the left-at-her-limit clause once, for the ladder, the bot stop and the buff cycle; was 6 in 3) | the pass ledger | A |
| WearReviewKeep | the wear review keeps pieces on its own for the visit | 1 in 1 | the set judge | A |
| SharedMemories | the pack and sale memories are read as process-wide statics | 3 in 2 / 23 in 14 (was 47 in 18; `SaleDesk` owns both memories, one per session) | one memory passed in, not a shared static | A |
| FieldCantripKeep | the field keeps a cantrip piece by its own test | 1 in 1 | the gear keep's cantrip rule | A |
| RetainedFlag | the retained flag is read in several places | 1 in 1 (was 4 in 3) | `VendorStock.Retained` | A |
| BuyLoadLine | the load line a buy stops at is `LoadLineOf(ground, trip: true)`, the loot's own line is `LoadLineOf(ground)` | 1 in 1 / 13 in 10 | LoadLineOf | A |
| LadderErrandPick | which ladder errand is due is decided in several askers | 6 in 4 (was 9 in 5) / 18 in 3 | `LadderErrandNow`, over AutopilotQuestRule.LadderCalls | A |
| ErrandSlot | whether the errand slot was tried is set in several places | 3 in 1 / 1 in 1 | `ErrandSlotTake` and `ErrandSlotFree` (AutopilotScenario.ErrandSlot.cs) | A |
| ErrandCalledAgain | whether an errand is callable again, and from when, is kept in one state | 1 in 1 / 13 in 4 | `ErrandAgain` (AutopilotQuestRule.cs) | A |
| ErrandDone | whether a quest errand is done is read beside QuestEnded | 3 in 2 / 2 in 2 | the station's done verdict, read once by QuestEnded | A |
| KillTaskTurnIn | when a kill task is turned in is decided beside the errand | 1 in 1 / 7 in 4 | `LadderKillTask.TurnInDue` | A |
| QuestDoneOnce | whether a quest is done for now is read from its timer in several places | 7 in 4 | one quest-timer reading | A |
| RetreatCounts | her retreats from a ground were counted twice (a fight retreat per cycle, a trip-out retreat per buff cycle) | removed (was 4 in 3): no count is kept; the first failure sets the ground aside once (`GroundFailed`, `AutopilotScenario.GroundFailure.cs`) | none: `GroundFailure`'s one rule | A |
| GroundHoldStores | a ground held back after a retreat is stored in several ways | 1 in 1 (was 9 in 5): the autopilot's one take of the lapsed give-ups (`StationAsideWatch`) | `ApproachHolds`, the one store: every writer gives a ground up there (a kill task's failed way or hunt too) and every reader asks it | A |
| StopLull | a stop's wait for the lull is kept by hand beside the one wait | 0 (was 3 in 2) / 3 in 3 (was 7 in 4) | `LullWait` (`S/Autopilot/LullWait.cs`): every wait for the lull, its read and its bound | A |
| InReachByHand | a read of "a hostile is in reach" by hand, or a wait built to read it: an end that takes her off the ground must not | 20 in 11 (the safe points where she stays, the stop's, the lease end's and the one wait's own) | `LullWait`, its departure wait | A |
| OwedTripWait | an owed trip's lull wait is asked through one method | 1 in 1 (was 2 in 1) / 6 in 4 | TripWaitsForLull, over `LullWait`; its limit is her file's `trip_wait_seconds` (`none` until proved), the same figure for the hunt's trip and the fight-back's | A |
| ManaLeave | leaving for want of mana is decided in several places | 1 in 1 | SurvivalRule (no fight path leaves on a mana line) | A |
| WalkHealthLeave | the walks leave on low health by their own test | 1 in 1 (`TravelLeg.LeavesOnHealth`; was 2 in 2) | the survival layer's health line | A |
| FighterRetreatShare | the share of health a fighter retreats at is typed once for melee (the hunt asks RecoveryRules.RetreatShare); the missile hunt's 0.5 is its own fact | 2 in 2 | one retreat share | A |
| UnkeptPromises | lines that promise a step no code takes | 1 in 1 (`AutopilotScenario.HomePassMana.cs`; the other three describe code that exists, checked 2026-12-16; was 4 in 4) | the code that keeps the line, or the line goes | A |
| PyrealWcidCopies | the Pyreal's weenie id (273) was typed in ten places | 2 in 2: the owner's line and the wire layer's `HousePayment.PyrealWcid`, which cannot read the client (`FoldedFactOwnersTests` holds them equal); the nine copies of the Session (the buff bot's kit, the sale rules, the villa's facts, the death drop model, the mage kit, the shop and villa stations, the stand-in's two) read the owner | `WeenieIds.Pyreal` (Contracts/AceFactIds.cs) | A |
| CreatureItemTypeCopies | ACE's `ItemType.Creature` (0x10) was typed in twenty-four places of the client (fourteen in the Session, among them one inline mask and the stand-in kit's target type, and ten in the avatars, movement, physics, the play checks and the retail UI) | 3 in 3: the owner's line, and `ItemUseRules` and `RadarRules` of the retail UI, which are pure rules and name no session type | `ItemTypeIds.Creature` | A |
| BusyCodeCopies | ACE's "you are too busy" refusal (WeenieError 0x001D) was typed in twenty-one places (thirteen constants, four switch arms, four inline tests) | 1 in 1 (the stand-in's `SwearAllegiance` opcode 0x001D is another number and stays) | `WeenieErrorText.YoureTooBusy` | A |
| MagicChatTypeCopies | ACE's Magic chat type (7) was typed in eight places | 1 in 1 | `ChatTypeIds.Magic` | A |
| RenaldFrontRoomCellCopies | Renald's front-room cell (0xA9B4013F) was typed in three places | 1 in 1 | `ShopLeg.RenaldFrontRoomCell` | A |
| ItemEfficiencyIdCopies | the item efficiency property (PropertyFloat 87) was typed in three places | 1 in 1 | `AppraisalIds.ItemEfficiency` | A |
| HealingKitWcidCopies | the Handy Healing Kit (628) and the Potion of Healing (377) were typed again by the Holtburg stations, the villa proof and the stand-in | 2 in 1: the owner's two lines | `FighterKit.HealingKitWcid` and `FighterKit.PotionWcid` | A |
| PrismaticTaperWcidCopies | the Prismatic Taper's weenie id (20631) was typed by the foci components beside the mage kit | 1 in 1 (the server mod's `BuffBotWire.TaperWcid` is its own copy, held equal by `FoldedFactOwnersTests`) | `GearKit.PrismaticTaperWcid` | A |
| DrainFirstLevelId | Drain Health Other I (1237) was typed by the mage kit and the fight's emergency beside the picker's own list and table | 2 in 2: the owner's line and the arena profile's spell row | `DrainPicker.LevelI` | A |
| ArmourConstantCopies | ACE's armour constant (200 / 3) was typed by the armour report and the protective value | 1 in 1 | `ArmorReport.ArmorMod` | A |
| VitalIdCopies | the vital ids (health 1, stamina 3, mana 5) were typed in twelve constants and the fighter template's list beside the mage template's | 1 in 1 | `MageTemplate.MaxHealth`, `MaxStamina` and `MaxMana` | A |
| AsideSecondsCopies | the 30 s a refill, a drain rule or a rest is set aside after a try that did not land was typed three times (the settings file's `DefaultSurvivalAsideSeconds` is the keeper's own wait and stays) | 1 in 1 | `FightScenario.RestAsideSeconds` | A |
| DanceSecondsPerManaCopies | the dance's seed of 0.09 s a mana point was typed by the rates and by the war pick's settings | 1 in 1 | `FightRates.SeedSecondsPerMana` | A |
| MeanWeightCopies | the weight of the newest sample in an exponentially weighted mean of a length (0.3) was typed by the fight's mean and by the trip's mean | 1 in 1 (was 2 in 2) | `FightScenario.FightMeanWeight`, read by `AutopilotScenario.TripMeanWeight` | A |
| RevitalizeCastCapCopies | the most Revitalize Self casts one refill of the stamina makes (6) was typed by the fight's refill and by the buff pass's refill after its dance | 1 in 1 (was 2 in 2) | `VitalsPolicy.MaxRevitalizeCasts`, read by `FightRefill.MaxCastsInARow` and `BuffCycle.PassRevitalizeLimit` | A |
| ComponentStackCopies | the least a component is given (5) was typed by the mage's kit and by the fighters' | 1 in 1 (was 2 in 2) | `GearKit.MinimumStack`, read by `FighterComponents.MinimumStack` | A |
| XpCallCapCopies | the most experience calls one spend makes (3) was typed by the level-up's spend and by the logistics station | 1 in 1 (was 2 in 2) | `XpSpendRule.MaxCallsPerSpend`, read by `LevelUpSpend.MaxCalls` and `LogisticsStation.MaxXpCalls` | A |
| SidestepDirectionCopies | the directions a sidestep probes on each ring (8) was typed by the hunting fight and by the skirmish's step for a line | 1 in 1 (was 2 in 2) | `FightScenario.SidestepDirections`, read by `Skirmish.LineStepDirections` | A |
| ManaStoneRefillShareCopies | the share of a worn piece's maximum under which a mana stone is used on it (0.5) was typed by the mage's keeper and by the fighters' recharge | 1 in 1 (was 2 in 2) | `ItemManaKeeper.RefillBelow`, read by `GearRecharge.RechargeBelow` | A |
| TriesFigureCopies | ten places gave a thing three tries and went on, each with its own typed 3: `FightScenario.MissesBeforeWalking`, `HuntScenario.BlockedBeforeWalking`, `FightScenario.RefusalRepeats`, `LinelessHoldsBeforeSetAside`, `LifeThroughMissesBeforeAside`, `PullWalkTries`, `AutopilotScenario.LadderErrandWalkTries`, `BuffBotRule.StopTries`, `WalkStops.StallStops` and the opener's `FightOptions.DefaultOpenerTries` (with `--fight-opener-tries` and the key `opener_tries`) | 1 in 1 (was 10 in 10) | `AutopilotSettings.DefaultTriesBeforeMovingOn`, her settings file's `tries_before_moving_on` (1 to 10), read as `OwnerFigures.TriesBeforeMovingOn` by each place, which keeps its own count and its own end; `WalkStops.Judge` takes the window from its caller | A |
| LootFloors | the least an item must fetch, and the least a burden unit must fetch, were decided beside her settings file's `[Loot]` line by the ground profile's `loot.min_value_per_burden` and `loot.min_payout`, by the loot table's floor in play (`CycleLoad.TableFloor`, the `TableFloor` verdict) and by the `floors` switch with its `report` mode; all of it came out (the owner, 2026-12-17). The rule now counts a copy coming back, and a loot plan on the bare rule (`rules.Plan(`) beside the loot step's `PlanRules`, which the corpse plan and the cantrip fetch's check before both read | 0 (was 10 in 4) | `LootFloors.Apply`, her `[Loot]` line (docs/loot-table.md, "Her loot floors"), laid by the loot step's `PlanRules` | A |

An errand starts straight and sells and banks at the town stop and the trip (docs/autopilot-rules.md, "Errands do not wait for a sale"), so no concern counts whether an errand sells first. An errand from home called on a
ground goes home by the autopilot's one way home, not by the quest station's own first leg (`ErrandHomeFirst`): the call is kept like the hunt's stock call (`ErrandCall`, `_errandPending`, `ErrandWait`) and starts from home
after the town stop. `ErrandGainRule.GainOf` reads the burden an errand's steps gain, for the stock's room. An errand from home called at home before the stay's stop has run (`_townStopDone`) is the same call, kept until the way
out: the cycle's check of a new cycle, an order's quest or errand and a cut errand resumed pass the stop too, and the order command has no pack check of its own.

The folds above leave these copies of a number on purpose:

- `BuffBotRule.RenewUnderSeconds` (2700) is the 45 minutes of the bot's hour under which a line sends her home. `BuffOptions.OneBuffCycleSeconds` (2700) is the duration of a level VI line. The numbers meet; the decisions are two, and tests pin each.
- A wcid typed as a member of a list or a table (the stand-in's vendor stock and art rows, the shortcut sets, `StarterPack`, the shop station's keep list) is data and is not counted.
- `ItemUseRules.TypeCreature` and `RadarRules.CreatureItemType` are pure rules of the retail UI that name no session type, and stay at their ceilings.
- The server mod's and the wire layer's own copies (`BuffBotWire.TaperWcid`, `HousePayment.PyrealWcid`) cannot read the client's owners; `FoldedFactOwnersTests` holds them equal.
- Other means have other weights: `FightPicker.Weight` (0.2, the live rates) and `MeasuredHeals.Weight` (0.4, the measured heals).
- `QuestStepLeg.DanceCastsPerBolt` (6) is three rounds of a Revitalize and a press toward one bolt, so it counts presses too; it is not the Revitalize cap (`VitalsPolicy.MaxRevitalizeCasts`).
- The 8 of the mana lines is three decisions: `BuffOptions.DefaultTransferTries` is the fizzles in a row that fail a pass (her settings file's `buff_transfer_tries`), `BuffCycle.FutileManaCasts` is the casts in a row that lift no peak, and `FighterComponents.ManaCastsPerLine` is the components a fighter's gate carries for a pass.
- The 0.25 of `ManaDance.StaminaFloorShare` is a share of her stamina, and `FightScenario.StaminaDrainMinYieldShare` is a share of a drain's expected gain.
- `TargetHealthModel.MinDrainYield` (20 health) is the one drain yield: the second copy, `MeasuredHeals.MinDrainHeal`, went with the old drain pick. `ManaLoopRule.DrainFloor` (20 mana, a stamina drain's cost and the press after it) is another fact.
- Deleted, not folded: `ResupplyRun.MaxStoneUses` (6) was read by nothing; `ResupplyRun.MaxRefillActs` (8, in ItemManaRefillStep.cs) is the refill's one bound.
- `JourneyContext.TownStockTries` (3, the stops that may fail for one ware in a run) and `WornManaWatch.FieldTriesAStone` (3, the tries one mana stone gets in the field) are two more counts of three that the one figure does not move: they were not in the ruling, and `TriesFigureCopies` names them as the two it passes over.
- Deleted, not folded: `BuffOptions.DefaultFightSeedSeconds` (90) and `--buff-fight-seed-s`. The fight's mean length only reaches log lines (the lookahead's horizon is the lookahead margin alone), so it has no seed: the first fight measured is the mean until the next joins it.

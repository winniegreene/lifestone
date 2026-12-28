# The session layer and the automation: the record

The dated record that goes with [session.md](session.md), under the same section numbers: how a fault was found (the
runs, the times, what the logs showed), the test lists, the slice and gate status, and paragraphs that later sections
replaced. session.md describes the code as it is; this file is how it got there.

- Nobody needs this file to change the code. Open a section here when the reason behind a rule in session.md is not
  clear from the rule itself.
- New entries are appended under their section's heading, newest last, one short dated paragraph each.
- The paragraphs below were moved out of session.md whole on 2026-11-22. Paragraphs that were rewritten in place on
  that day are not repeated here: their earlier wording is the file as it stood before, in git
  (`git log --follow docs/session.md`).

## Preamble (as it stood on 2026-11-22)

The engine-free layer between the network session and everything that plays the game: the GameState reducer, the
event bus with its raw tap, the Action API with completion handles, the player tools, the recorder and replayer, the
loopback gate and the headless host ([automation-vision.md](automation-vision.md) §2 and §4, phase A0;
[m2-log-in.md](milestones/m2-log-in.md) DoD 13). It lives in `src/Lifestone.Client/Session/` and
`src/Lifestone.Headless/`, and is owned by the M2 state track.

**Status: contract (step ST0, checkpoint C-state) plus steps ST1 to ST17** (the game-thread context, the
loopback gate, the event bus, the per-object message gate, credentials and options, the recording format, the
reducer's login and world phases, offline sessions with stand-in data (checkpoint C-state-offline), the Action API with
its trackers, the movement channel and intents, the player tools, the live session and its bootstrap (§18), the
replayer (§19) and the headless host (§20)); ST16, the movement scenarios, is built too (§24 to §27). The
surface in §2 to §10
is what the other tracks code against: portal, avatars, physics and the retail UI in wave 1, and the Godot tracks in
wave 2. After the checkpoint it changes only additively, and a change goes through the lead and is recorded here
(§13). The behaviour lands step by step (§12); until a step lands, its members are **loud stubs**: they throw `NotSupportedException` with a `TODO(state): <member>
is not built yet (<step>)` message and, where a log sink is at hand, write the same line as an ERROR. Nothing fakes
success.

The network names come from the net track's contract (checkpoint C-net, `src/Lifestone.Net`): `IAcSession`,
`IAcSessionSink`/`IInboundMessageHandler`, `InboundDispatcher`, `IRawMessageTap`, `AcCredentials`, `SessionPhase`,
`SessionFailure`, `LinkStats` and the message records. §11 maps them onto this layer.

## 12. Steps

**`QualitiesWeenie` moved to ST16.** m2-plan lists it in ST13 as `QualitiesWeenie : IMotionWeenie`, the player's weenie
read from `Self.Qualities` (run and jump skills, burden, stamina). Its interface (`IMotionWeenie`, now with
`IsThePlayer`, `TryGetJumpVelocity` and `TryGetJumpStaminaCost`, and physics' `IPhysicsWeenie` above it) and the
formulas it must call (`MovementSystem.GetRunRate`, `GetJumpHeight`, `JumpStaminaCost`; `EncumbranceSystem`) are the
avatars' and physics' (on master since the wave-1 merges), not on this branch; writing them again here would make a
second copy. It is built with ST16, after the branch takes the physics and avatars merges (master 0adb3d9, d118581).
Until then nothing binds the player's run rate, jump and burden from the session: physics' PH7, G5 and G6 wait for it,
and ST13 stays partial.

## 13. Differences from the m2-plan §4.7 sketch

- `GameSession`, `SessionBootstrap` and `SessionOptions` are in `Lifestone.Client.Session`, not in `Contracts/` (§1).
- The events use net's types where net has one (`SessionPhase`, `SessionFailure`, `CharGenResult`, `PhysicsState`,
  `ServerMotionState`, `ModelData`), instead of copies.
- Added: the `CharacterSelected` event; `IEventBus.Count<T>`; `GameSession.FrameTime`; `ActionHandle.Summary` and
  `ActionStatus`; `ActionKind`; `ToolHandle<T>` derives from `ActionHandle`; `ToolAvailability` travels in
  `ToolsUnavailable`; `Booted.Banned`; `CharacterCreateResult.Restore`; `ObjectStateChanged.IsSelf`; the motion and the
  model in `ObjectMotionChanged` and `ObjectDescChanged`.
- `ObjectMoved.Velocity` and `Placement` are nullable (the update may carry neither).
- A re-create publishes one `ObjectCreated(Recreated: true)`, with no `ObjectDeleted` before it.
- `Tick(now)` takes the host's frame time; timeouts read the session clock (§3).
- The session keeps the credentials until it is disposed, so `Reconnect()` takes no secret.
- Added in ST1 to ST6 (all additive): `SubscriptionSet` in the contract; `GameThreadSynchronizationContext` and
  `LoopbackGate` beside `GameSession`; `SessionOptions.Errors`, `Parse`, `FromArguments` and the constants
  `MaxBudgetMs`, `MaxCharacterNameLength`, `DefaultRecordDirectory`; the `Credentials` and `Recording` namespaces.
  Internal, for tests and ST13: `SessionBootstrap.CreateLiveWith` (the dat check as a function and the socket
  factory), `SessionBootstrap.Runner`, `LanguageIterations` and `ToDddIterations`.
- Added in ST7 to ST8 (all additive): the events `ObjectSoundPlayed` and `ObjectScriptPlayed` (retail parks sounds and
  scripts for unknown objects like any SmartBox message, so they belong to the reducer); the `StandIn` namespace
  (`StandInSessions`, `StandInCharacter`); `GameSession.Reducer` (internal). `GameSession.Reconnect` on an offline
  session resets it and runs its stand-in again (the disconnected screen's button works offline too). The m2-plan
  sketch's `StandInSessions.CharacterSelect(h, params string[] names)` takes `StandInCharacter`s instead, so a stand-in
  can be pending deletion.
- Added in G2 U3 (additive): `StandInSessions.AnswerLocally(h, delay)` and `DefaultAnswerDelay`, the opt-in stand-in responder for
  `--retail-ui=standin`. An offline session that calls it answers `DeleteCharacter`, `RestoreCharacter` and `CreateCharacter` itself,
  0.6 s later on the session clock, through the same reducer: a synthetic F655 acknowledgement and F658 (the character pending deletion,
  ACE's 1), an F643 `Ok` for a restore, an F643 `Ok` or `NameInUse` for a create. Every other server action stays refused
  (`ActionOutcomeKind.Refused`), a session that did not call it refuses all of them as before, and a live session cannot have one
  (the call needs an offline reducer; the Action API reaches the responder only when it has no network session). Also additive in the
  contract: `GameState.ConnectionLost` and `FailureMessage` (the screens' view of a failed session) and `CharacterCreateResult.ResultCode` and
  `Succeeded`, so the retail UI names no network type.
- Corrected documentation only: `DropReason.StaleTeleport` and `Stale` (retail's error count belongs to a stale position
  with a newer teleport sequence, not to `StaleTeleport`), and `ChatLine.ChatType` for WeenieError lines.
- Added in ST9 to ST12 (all additive): `MoveIntents.Bind(IPlayerMovementIntents?)` (the sketch left the binding
  open); `PlayerTools.LastStatus` and `PlayerTools.PlayerAccess`; the `Lifestone.Client.Session.Tools` namespace
  (`PlaceRequests`, `AceLocText`, `PositionAgreement`). `ToolsUnavailable` is published for `ModMissing` (the reducer)
  and `NotLoopback` (the tools, once); leaving the world refuses pending tool requests without one. `Quit` has no
  timeout: it is `Sent` at once. QueryHealth and the movement intents have rate limits D49 did not list (4 and 20 a
  second).
- Added in ST13 to ST15 (all additive): `SessionBootstrap.CreateLive`'s optional last parameter `RecordingHeader?
  recordingHeader` (the sketch had no way to name the runner or the scenario of a recording); `GameSession.Reconnects`,
  `GameSession.WaitForInboundAsync` (the headless loop's wait; the sketch left the host's wait to net, which a Client
  host cannot name); the `Hosting` and `Scenarios` namespaces; `GameStateDigest`, `SessionReplayer` and `ReplayResult`
  in `Recording`. `GameSession.Link` is the current network session's counters (a reconnect starts a new one at zero).
  Local notice 7 (`SessionReset`) is new: a reconnect's reset, recorded so a replay resets too. `QualitiesWeenie` moved
  to ST16 (§12).
- Added in the ST13 to ST15 review fixes (additive): `GameSession.Corrections` (the player's force-position
  corrections, the verdict lines' `corrections=`); `IScenario.WhereMaxMetres` and `IScenario.Unmatched`;
  `HeadlessRunResult.Corrections`, `WhereMaxMetres`, `Unmatched`, `CouldNotStart` and `StartFailure`;
  `HeadlessCharacter.RetailSkillClasses`, its skill-class constants and `Intent(name, skillClasses)` (the one-argument
  `Intent`, which left every skill inactive, is gone); `LoginScenario`'s `skillClasses` parameter (required with
  `createCharacter`) and its `where` step, `Where` and `WhereMaxMetres`. Internal, for tests: `SessionBootstrap.CreateLiveWith`'s
  `credentialsObserver`.
- **The headless verdict line** follows m2-plan §4.14 exactly (`headless done scenario= ok= corrections= where_max_m=
  unmatched= recording=`). The ST15 draft printed `stage=`, `phases=`, `logincompletes=`, `errors=`, `warnings=`,
  `seconds=` and a `failure=` text instead; those now live in the log and the `--summary` JSON only. Remaining gaps:
  `where_max_m` is one check after arriving (the login scenario does not move), `none` when the run failed before it;
  `unmatched` is 0 because the login scenario sends no movement (physics' `MovementAudit` feeds it from ST16).

## 16. Offline sessions (ST7b, checkpoint C-state-offline)

- *Creatures with health (retired by M4 4.1 t2; history).* `StandInObject.MaxHealth` (with `XpOverride`, `Height` and `WeenieClassId`); `StandInTusker.Make` is the Tusker Slave (wcid 1628, Setup 0x02000964, attackable, 30,000 experience, placeholder maximum health 400). A visit lists it as an object; a check places it with `StandInServer.Place(creature, AcPosition)` or `PlaceNear(creature, offset)` (an offset in AC axes from the player's position). QueryHealth answers its real fraction (0x01C0, read when the query is sent); an attackable object without `MaxHealth` still answers 0.6. A tusker made without `attacks: true` does not move or attack (`damage_taken` stays 0 offline for the fight's checks); a tusker placed with `StandInTusker.Make(..., attacks: true)` attacks (the stand-in's death, below); a dead one is removed 2 s after its Dead motion and not respawned. The stand-in does not turn the caster to the target (ACE does).
- *The fight's placeholders (retired by M4 4.1 t2 with the creature; history; each was a logged `TODO(...)`).* `m3-standin-tusker-stats` (maximum health 400, level and motion table are ACE's world database's; the check reads the motion table and height from the Setup), `m3-standin-spell-damage` (damage is `[0.275, 0.45] x power` from a seeded generator, so Flame Bolt VI deals 69 to 112; no resist, critical, rating or skill bonus; the damage type is read from the spell's name), `m3-standin-projectile-weenies` (levels the extract lacks, such as Flame Bolt VII, wear their line's projectile; the weenie's base physics state, the speed for an unknown line and the extra projectiles of volleys and blasts are not known), `m3-standin-projectile-range` (a miss ends at `min(range, 75 m)`; ACE's physics ends it), `m3-standin-object-sizes` (the radii and heights of the caster 1.8 m, the target 0.48 m and the projectile 0.1 m are placeholders; the target stands still, so there is no intercept solver), `m3-standin-corpse` (a creature still makes no corpse and the real animation length is the motion table's; the player's own corpse exists since 3.2 db, below) and `m3-standin-level-up` (the kill's experience is added without ACE's `CheckForLevelup` or the level cap; the stand-in logs when a level boundary is crossed).
- *The fight play-checks (M3 3.1; the file was removed in M4 4.1 t1, with its rows).* Section 31 gives the whole loop offline. The cast is Confirmed when the projectile is created, so a check waits on `BoltsHit + BoltsMissed >= BoltsLaunched` (`StandInServer.BoltsLaunched`, `BoltsHit`, `BoltsMissed`; `StandInServer.Kills` was removed by M4 4.1 t2) before it judges. The new model runs only when `Visit.ProjectileSetup` is set (the play-checks set it).

- *The attacking tusker (retired by M4 4.1 t2; history).* A tusker placed with `StandInTusker.Make(..., attacks: true)` (`StandInObject.Attacks`, default false, so the fight's numbers are unchanged; placed creatures only, a visit's objects never attack) attacks a player within 2 m (placeholder reach) every 2 to 3 s: the attack stance, a swing (UpdateMotion F74C with an attack action, high, medium or low at random), and 0.5 s later a strike that hits 70% of the time for 8 to 16 piercing damage or is evaded (all `TODO(m3-standin-tusker-attack)`; an allocation-free 10 Hz poll with one cached delegate).
- *A hit, in ACE's order:* 0x02E9 health, 0x02E9 stamina in a combat mode, 0x01B2, F750 hit sound, F755 Splatter, F750 wound sound at a tenth of the health or more; an evade is 0x01B4; a blow under the lifestone protection is 0x028A 0x0502 and F755 ShieldUpBlue.

## 20. The headless host (ST15)

**Tests**: `HeadlessRunnerTests` (the login scenario against `ScriptedAceSession` with portal space's real timings, its
recording replaying to its digest, the verdict line against §4.14's pattern for a passed and a failed run, counted
corrections, a server position that disagrees, character creation and choice, an Admin access, a missing mod, the time
limit, the mod-ready refusal, a refused account's fixed failure, each refusal's phrase, a throwing frame,
cancellation), `HeadlessCharacterTests` (the skill classes over stand-in costs and, with the dats, the end of
retail's), `DataOnlyAttachmentsTests` (with a table and, with the dats, the Training Academy), and in
Lifestone.Loopback.Tests: `HeadlessProgramTests` (help, bad arguments, holtburg-laps and academy-exit checking the backend first, no backend, no mod, a relative
runtime folder, `--workers`'s warning, and, with the dats, a refused account on a stand-in checkout: the verdict line,
no username in it, no recording left; no network) and `HeadlessLoopbackTests` (`[LoopbackFact]`,
skipped without a backend with the mod ready: a real login that enters and leaves the world with one LoginComplete and
a recording that replays to its digest, and the real test password's count in the recording and the log, which must
be 0).

## 27. The full login checks (G6 W12, slice b5)

**The G7 gate and the burst frame (`TODO(login-burst-frame)`).** The live gate on c72ef44 (`smoke.ps1 -Backend require`) passed every step except one `login-check` run: its frame at the world-entry message burst (`stage=entering`, 1.3 s after Enter, before the tunnel; no collection, no pipeline compile) took 53.0 ms, over the 50 ms rule. Two reruns of `login-check` and `login` measured 43.3 / 32.6 ms and 37.5 / 31.8 ms and passed, and the lead accepted the gate on the reruns. The frame is the one that handles ACE's world-entry burst (the PlayerDescription with 138 enchantments, the first CreateObjects and their log lines) and it sits near the 50 ms limit live; profiling it is the named TODO `login-burst-frame`. It is recorded here as it happened, not as a pass: one failed run in the gate, two clean reruns.

- **Not run here:** the tools panel's Places and Where am I (`--tools-check`) are done by hand in the visible-window review.

## 29. The mage: stats, the build scenario and BSD Mage (M3 1.1)

**Tests.** Offline: `MageBuildScenarioTests` (20) run the whole headless run on `ScriptedAceSession` and `ScriptedMage` (a model of ACE's xp, stat and spell answers over a synthetic XpTable): create and build, ready,
past 126, short, chunking, a refused raise, an unknown spell, an unfixable template, a full account, pending deletion, case, a short table, the verdict's key=value form and its single log line, the 5/526 creation start, the scripted ACE's fixed credit costs and list caps, the level and experience cross-check, the stale-mod status check, the keyed wait timer. `ScriptedMage` is deliberately stricter than the template: it holds a fixed copy of the Aluvian SkillTable trained costs, refuses a raise past the list's end with ACE's refusal line and starts the creation-trained skills at 5 ranks / 526 XP. The stand-in cannot run it (its local session has no Login or EnterWorld).
Live, written and compiled but **run by the lead** (the loopback rules): `StatsLiveTests` (on `Lifestone Throwaway`: the four actions confirm, and the experience and credits ACE takes equal the tables), `ModVerbsLiveTests` step 37 (on `Lifestone Throwaway`: one `spell learn` of the profile's first 128 ids, a multi-fragment request, answers 128 outcomes, none unknown) and
`MageBuildLoopbackTests` (the scenario twice: the first ends `ready` or `built`, the second `ready` with `built_steps=0`); both are described in `tests/Lifestone.Loopback.Tests/Session/README.md`.

## 30. The buff leg: `--login-check=buff` (M3 2.1 s3, fix A; D20, D22, D25, D27, D28; DoD 5, 6 and 13; M4 4.1 c, DoD 14)

**Offline.** The verdict is tested without Godot (`BuffLegVerdictTests`); the smoke judge `Test-RecordedSources` is run for real by `BuffLegJudgesTests`; the runner's stage machine is not tested offline (no stand-in serves BSD Mage and a cast on the player's body is the game's own, `docs/avatars.md` section 17): the lead's live leg is its proof.

**The options.** The leg reads the `--buff-*` options (M4 4.1 c; `m3-buff-leg-options` is closed): with none given, the defaults are the ones it used before.

## 31. The fight loop (M3 3.1; D10, D12, D21; DoD 3, 7, 8, 9, 11)

**`FightLiveTests` (`tests/Lifestone.Loopback.Tests/Session/FightLiveTests.cs`, `[LoopbackFact]`; the lead only).** Runs `FightScenario` against the real ACE (the mod ready, BSD Mage built): the scenario ends without a failure at stage "done"; `kills >= 1` and `damage_dealt > 0`; projectiles seen and logged with their create position, velocity and Setup; not every cast a miss; the player did not die; the level is I-VII. It is what proved the projectile attribution rule live (below).

**Tests.** `BlackSpawnDenTests` (retired by M5 item 2: `GroundRulesTests` and `HuntingGroundTests` hold its facts; section 52), `WorldObjectTableQueryTests`, `FightTallyTests` (s0); `FightScenarioTests` (scripted runs, the dat-backed planner and level tests, the arena-here run, `ChooseLevel(skill)`); `HeadlessFightOptionsTests`; `StandInFightTests` (fb); `ProjectileFlightTests` (fc, `docs/avatars.md` section 16); `FightLegRunnerTests` (sampler, plan, verdict wiring, option routing, the smoke step and its time) and `FightLegVerdictTests`; `GameChatTests` gained two (`docs/retail-ui.md` section 21.2). The runner's stage machine is not tested offline (no stand-in serves BSD Mage and the player body is the game's own), and `GameFightWalk` has no offline test (the Game project has none): the lead's live leg is its proof.

## 32. The death loop (M3 3.2; D17, D33-D36; DoD 9, 10, 11)

- *Tests.* `DeathScenarioTests` (scripted ACE in ACE's order, the stand-in for the gear and re-gear; the unbuff race, a respawn elsewhere, the missing-object failure and the freeze), `DeathTallyTests`, `DeathLegVerdictTests`, `DeathTrackerTests`, `DeathActionCodecTests`, `DeathSendTests`, `WorldObjectTableFlagQueryTests`, `HeadlessDeathOptionsTests`, `LoginCompleteWaitTests` (the closed F747 gap). M4 2.2 s1 adds the corpse trip's tests: `DeathScenarioTests` (the partial `DeathScenarioTests.Corpse.cs`: the happy path, each skip, each abort, a death on the trip, the frozen fields), `DeathLegVerdictTests`, `DeathCorpseOptionsTests`, `DeathLegRunnerTests` (the fifth slot) and `GearScenarioTests` (a kit item in the pack).

**The loopback tests (the lead only; `[LoopbackFact]`, `DeathLive.Run` in `DeathLiveTests.cs`).** `IncomingDamageLiveTests.The_unbuffed_mage_among_the_tuskers_takes_a_blow_and_its_health_share_falls` (DoD 9): `StopAfterHits`; `hits_taken >= 1`, `damage_taken > 0`, `health_min_pct < 100`. `DeathLiveTests.The_mage_dies_to_the_tuskers_respawns_at_Holtburgs_lifestone_with_vitae_and_is_regeared` (DoD 10): `died == 1`, `vitae > 0`, `respawn == lifestone`, the death's own corpse (`corpse >= 1`, review R1), `gear_restored`, `purged >= 1` when it suicided, the vitals between 60% and 90%, hits and damage above 0. What each proves is the DoD line it names; neither is part of `slice-check`. `DeathLiveTests` runs `DeathStages.All`, so it includes the trip since M4 2.2 s1; it prints `death_live_corpse ...` and asserts nothing about the corpse fields (a skipped or aborted trip is a legitimate live outcome). M4 3.1 d2 adds the decoy loop's assertions to the same test: the old DoD 10 assertions read the FROZEN verdict fields where the fight and the trip could move a live tally (`died`, `vitals_pct`, `hits_taken`, `damage_taken`), and `decoy_safe=yes`, `gear_dropped=0`, the corpse's listing at least 6 entries (level/20) with `decoys_dropped >= listed - 1` (a flat `decoys_dropped >= 6` fails one run in three by design: the unneeded Mana Scarab, 15,000, ranks among the top drops and N is 6, 7 or 8), `decoys_recovered == decoys_dropped`, `rebuffed=yes` and `den_kills >= 1`; a field that is n/a fails the test naming it and the trip's state. It prints `death_live_decoys ...`. The ceiling for the headless run is 2,310 s (900 + 630 + 180 + 600); expected 10 to 15 minutes.

**Live facts (the lead's rounds, 2026-10-17; the bundled ACE).** The bind took with the attune line seen (one round in 5.7 s), the approach walk bringing the player from 5.4 to 6.6 m away to 0.8 to 2.5 m of the lifestone. The unbuff suicide purged (`purged=1`). Unbuffed among the Tusker Slaves the mage was hit (3 to 7 hits, 56 to 135 damage; evades too) and **died in 11 to 22 s** (`death_s`; its maximum health was 174), the protection having been dispelled by the teleport (`protected=0` in every round). The respawn was at Holtburg's lifestone through portal space (`respawn=lifestone`), the vitals 75.6 to 76.5% three seconds after the arrival, `gear_restored=yes worn=5` with the kit 59/59. **The vitae climbed 5% a death and reached ACE's 40% cap** (D35; at the cap a 1% step costs about 35,000 XP, a kill gives 30,000): BSD Mage is at the cap and stays near it. The leg's last live run: `bsd-death ok=true died=1 vitae=40 respawn=lifestone vitals_pct=75.6 gear_restored=yes worn=5 hits_taken=3 damage_taken=78 death_s=21 death_frame_max_ms=11.0 fight_frame_max_ms=13.4` (an earlier run read 16.7 ms); the frames hit, dead and lifestone were taken and the corpse frame was given up by name. Every earlier `respawn=elsewhere`, "inventory-unsettled" and no-UseDone failure is one of the fixes above (the attune line, the approach walk, `ReleaseDeletedHeld`, the freeze). The live gate (the worst of three, the full smoke) is the lead's and not recorded here.

## 33. The M3 4.2 polish pass (D39-D43)

- **The hero video's live takes (h).** The capture, edit and measure scripts for the M3 hero video are under `cache/m3/4-2/hero`; see
  [hero-video.md](hero-video.md) §8.
- **The loop's log lines (h).** The legs' log lines the hero video uses as beat anchors: the cast landed, the cast confirmed (the
  projectile), the fight is won, the death (the tuskers killed the player) and the regear done.

## 34. The fighter (M4 1.1; D1, D9, D13, D14; DoD 2)

Tests. `FighterBuildScenarioTests` (5, `Client.Tests/Session/Fighter/`) run the whole headless scenario on the scripted ACE (`ScriptedAceSession` with `ScriptedFighter`, a model of
ACE's `xp`, stat, `item`, wield and place answers; call `Pump()` each step): create from nothing, ready, partial, other characters untouched with a full account and a refused
grant, and the name check. The stand-in cannot run a build (no Login or EnterWorld), as for the mage. `FighterBuildLoopbackTests` (`Loopback.Tests/Session/`, the lead runs it)
asserts `fighter=ready level=40 template=ok`, a second run that sends nothing, and the Advancement chat (type 0x0D): "You are now level N!" after the xp step, "Your base ... is now N!"
per raise, none on the second run.

## 35. The hunt loop and melee and missile (M4 1.2; D10, D12; DoD 3, 4)

*Tests.* `HuntScenarioTests` (`tests/Lifestone.Client.Tests/Session/Fighter/`, 10) run the scenario on the offline
stand-in: melee kill and return, missile with the swap and the restore, a refused target excluded, the next cell, the
unlisted fallback, nothing near, potions and the regeneration wait, the retreat under 30%, the wrong character, the forest
row refused, and the options.

**The live tests** (the lead runs them; `tests/Lifestone.Loopback.Tests/Session/`): `MeleeLiveTests`, `MissileLiveTests` and
`HuntLiveTests` (with `HuntLiveRun`, the shared harness). Their recordings go to `cache/m4/1-2/live/`. `AttackCaptureLiveTests`
was the research capture and is removed; `cache/m4/1-2/capture.md` is its note.

**The live tests (M4 3.1 s4; the lead runs them).** `HuntLiveRun.Run` honours `--hunt-ground` (the options' ground row is passed to the scenario; before s4 the headless hunt always went to the belt) and takes the command-line options (`Run(output, name, quitAfterSeconds, params string[] args)`: `--hunt-kills`, `--hunt-seconds`, `--hunt-ground`, `--heal*`, `--loot*`); the recovery options always travelled inside `HuntOptions`. `HuntLiveTests` gains the loop test (the belt, `--hunt-kills=3 --hunt-seconds=300`, 2400 s limit; prints `hunt_loop kills= looted= loot_skipped= heals= kit_uses= potions= returned=`; asserts `returned=yes`, the verdict composer's `ok` and `kills>=2`). `HealLiveTests` (Loopback; it replaces the capture test, which is removed) has two tests. Test one is Holtburg Hunter in one session through `IActionApi`: a kit at the full vital (the outcome is recorded as `heal_full=`, not asserted), the forest hunt for damage (recovery off, 150 s), at Holtburg a kit use (Confirmed, Healed or FailedRoll, Structure down by one, a Healed amount at most the missing health) and a potion while under the maximum (Confirmed, Drank 1 to 25, the stack down by one), and a second kit use while under 90%; it prints `heal_live kit_uses= healed= failed_rolls= potion_points= wasted= health_before= health_after= heal_full=`. Test two is BSD Mage: a kit from the `item` verb is refused 0x04FC and the kit is dropped, the pack as before; it prints `heal_mage ...`.

## 43. The client-side object cull (M5 item 0 c1; D16; DoD 1)

**Tests.** `ObjectCullTests` (the cull's rules) and `ObjectCullAllocationTests` (its allocation); `ObjectCullCellsTests` (two dungeon cells
that do not see each other; a step into a cell that sees the object; a building cell; a list not known yet; no lists, the whole-landblock
rule and the TODO once); `ObjectCullDenTests` (in the same file: the Black Spawn Den, 0x0105, with the headless host's provider; it skips
without the dats).

## 44. The soak line, one log and Godot's errors (M5 item 0 c3, c5; DoD 1, 13)

**One log file (`m5-log-triple`).**

## 45. The outcome-aware caster and mana inside the fight (M5 item 1; D13-D15, D26, D27; DoD 2, 3)

**The tests (offline, `tests/Lifestone.Client.Tests`).** The test count baseline is 9,529
(`tests/Shared/test-count-baseline.json`).

| Class | What it proves |
|---|---|
| `CastAttemptTests` (with `CastAttemptAllocationTests`) | each preset reproduces its caller's rule; every preset family waits out a busy 3 times and ends `Busy` on the fourth, counted (fix A, 1-R6); `Timed` checks the mana before a retry (1-R1); an unproven Sent cast is not `mana_landed` (1-R16); D14; the mana tries and their floor; each end; the kill switch and dry run inside an attempt; the chat proof's table; the tally's fields; `Step` and the proof allocate nothing |
| `CastAdoptionTests` | the callers' sends are Automation; their casts go through their attempts with today's counts (the keeper, harm-heal, recall, the pre-trip heal, the script legs); the kill switch and dry run end each one named. The heal station has no offline rig (`TODO(k4-heal-station-offline)`) |
| `KillSwitchCastTests` | a queued cast, a waiting try, a buff pass after its second cast, a mode change and dry run: each stops with nothing sent after it; releasing the switch lets a new pass run to its end |
| `ManaConversionModelTests` (with `ManaConversionModelAllocationTests`) | item 0's landing chances and means; the distribution; the exact integration against the Halton one; the seeded sample; ACE's draw order; the to-even rounding; ACE's skill chance; the try floor; the landing chance, the floor and a roll allocate nothing |
| `StandInCastManaTests` (in the same file) | an untrained stand-in pays the base; a cost over the mana held is refused with 0x0401 at once, charging nothing, and every press is refused again; a fizzle costs 5, and a player under 5 is refused; a trained stand-in pays the rolled cost; the same description gives the same costs |
| `ManaOrderTests` | the steps and their conditions; `--cast-mana-tries 0` as today's order; the fighters' order and cap; the stamina rule; the pre-emptive transfer; the options and their errors; a decision allocates nothing |
| `FightManaTests` | the bolt from its floor with each refusal counted, the 0.25 s gaps and `spells_cast` (a seed that refuses three tries, fix A 1-R5/1-R10); the mana wait from the first refused try to the landing (1-R9); the dance under the floor with each press and gap counted; the rest set aside after a health fall while a tusker hits, and a bolt during the aside (1-R3); a fight ended mid-dance keeps its presses (1-R11); the kill switch fails the fight at once (1-R15); a potion at low stamina; the rest for stamina, then the dance; the dance before the bolt at 90% stamina with 100 mana missing; `--cast-mana-tries 0` as the ceiling wait; the waits and both rates on the fake clock; `--fight-minutes`, `--fight-kills 0` and the killed list; `--fight-max-level 6` choosing VI; the re-choice after a buff change; the fight options' parse and errors |

The other offline tests changed with the rules (`BuffCycleTests`, `BuffScenarioTests`, `FightScenarioTests`,
`GearScenarioTests`, `RebuffDriverTests`, `VitalsKeeperTests`, `HeadlessFightOptionsTests`, `StandInCastSequenceTests`,
`StandInActionsTests`, `StandInFightTests`, and the `ScriptedCaster` test double; fix A added `HarmHealScriptTests`' fizzle at the affordable edge and changed `FcaRecallBusyTests`' busy answer from an end to three waits and resends); they now assert the Automation
source, the stand-in's 0x02E9 before its effect, and the fight's new fields.

**The live checks (lead-run).** `KillSwitchBuffLiveTests` (Loopback, Account test, Lane solo; `LoopbackFact`; BSD Mage)
arms the kill switch after a forced pass's second confirmed cast. It no longer requires two casts sent (fix B, review
1-R2): it records the clock when the switch is armed, requires that no Automation cast was queued at or after it and
that the pass ended `Failed` naming the kill switch, checks that an Automation mode change is accepted after the switch
is released, and reports `casts_sent=` and `queued_after_switch=` (a count, not judged).
`DenMeasureLiveTests.FightDance` and `FightDanceVi` (above) are the live reads of the fight's mana.

## 47. The wire and the read model: questions, property updates, login notices and six actions (M5 6 w1, w2; D31, D32; DoD 11)

**The real recordings.** The five recordings under `cache/sessions` still replay to their trailer digests, since the digests were not changed by design. A recording whose final state holds a 0x02D9 value would now differ in `qualities.instanceIds`, because 0x02D9 is applied; none of the five does.

## 56. The level-80 mage and the fight's toolbox (M5 item 7; D86-D90; DoD 13)

Nothing in this section was run live or in a loopback: the rehearsal, the soak and the item-end checks are the lead's.

## 57. The ladder as data (M6 item 0 a1; D17, D26; DoD 1)

**Tests.** `LadderTests` (load, order, contiguity, `RungFor` at every edge and outside, the pending rule both ways, missing and unknown fields by path, the vocabularies) and `HuntingGroundDatTests` over every ground the ladder resolves (the catalog's dungeons and the two named outdoor keys; `LadderTests` asserts the coverage).

## 58. The quest loader (M6 item 0 a2; D26; DoD 7)

**Tests (M6 5 Q1, Q2, F1).** `QuestProfileTests`: the quest files load; the steps come in order; a missing and an unknown field each fail naming the file and the path; combine and apply fail loud; each item-5 kind loads with its fields and fails by path without each one, or with a field it does not use; the new step fields refuse a bad value and refuse themselves on the other kinds; the level and the experience load, compute ACE's proportional award and are read strictly; the timers' round trip and next due time. `QuestReadsTests`: ACE's exact strings (thousands separators, a plural with spaces, the complete and the not-complete counter, the give lines and the four refusals, an NPC name with a comma); a line before the mark is ignored; a tell is never read as the server's line. `QuestConfirmRuleTests`: the five kept types get No; types 1 and 4 are left even for a step; other types are left; the step's own question gets its answer; the line format. `QuestTimersStoreTests` (Q2): the store's round trip.

## 59. The fresh climber Winnie and the Pathwarden (M6 item 0 a3, f1; D5, D7, D25, D34; DoD 2)

**The bridge and the lane.** Before the Academy station (section 60) existed, `--scenario=academy-exit --character=Winnie` walked her out of the Academy. `AcademyExitScenario` is now a fixture for the other characters' baselines. The live lane is `-GameArgs:'--scenario=climber-create --fresh-character'`, then `--scenario=academy-exit --character=Winnie`, then `--scenario=journey --journey=climber`. The pre-journey recovery place to Holtburg (`JourneyScenario.cs:284-306`) is replaced for the climber by section 60's cheat-free known state.

## 64. The outskirts profile (M6 item 0 belt; D33, D17)

**Why not the belt.** `low-b-belt` (generators 1999 and 2001) sits 4.3 to 8 map units out (1 to 2 km), with band 8-20 and creatures to level 30. The pinned `encounter` table has nearer generators: 2007 "Newbie Aluvian Generator" (355 cells within 5 units, nearest 0.85), 1996 "Low A Aluvian Generator" (218 cells, nearest 2.69, levels 2-15) and 5150 "Harmless Aluvian Generator" (bunnies and chicks, levels 2 and 4). Generator 2007 is the spec's "drudges, mites L8".

## 66. The spell plan by level (M6 item 1 a; D4, D41)

**Tests.** `SpellPlanTests` (the chance and its 43- and 42-over lines, `LevelAt` at both edges of each level, the projection, every rung, the seven lines; three read the dats). `LadderTests` (`plan_cast_chance` missing, out of range or text; the computed table and its sources). `LadderLineTests` (the D41 cap, the element's line, the two stops, `DenFightBuff`, and a scripted ACE at level 5 on the outskirts that writes `ladder: bolt: fire Flame Bolt plan=1-2 live=...` and passes `cast-chance=0.95`).

## 69. The buy-trip (M6 item 1 d; D12, D40)

**Closed and open.** Closed: `m5-platinum-stock` (the loud stop is the trip: `BuyTripTests`) and `m6-carried-scarab-restock` (`BuyTripStation`; `BuyTripTests`, and `BuyTripLiveTests` for the lead to run). The old tag text remains in `GearKit.cs` (lines 160, 339 and 371, item 2's file); the startup audit's text and the `FightScenario.cs` comment now name `TODO(m6-buy-trip-autopilot)` (M6 1 fix, 1-R4), which is the tag the stop carries until a plan calls the station (item 4's hop). New: `m6-buy-trip-town-network` and `m6-scrivener-town-network` (item 4: the Town Network hop closes both stops), `m6-buy-trip-notes` (item 4 or later) and `m6-buy-trip-seller` (a guard). Closed by M6 4 t4a: `m6-buy-trip-town-network` (the station by the hop; `BuyTripTests`, `TownNetworkTripDatTests`); new open: `m6-neydisa-walk`.

## 71. The picker by band and the debuffs below VI (M6 item 1 f)

**Closed.** `f10-debuff-levels` (`DebuffRows.FromSpellTable`, `LowerLevelEffects`; the picker scores I to VII), `f10-picker-data` (one appraisal per class; the name stays for a class answered with no health), `m5-war-pick-data` (every element's bolt rows), `f11-unknown-kind` (every kind has its rule, and a value outside the enum fails), `f10-debuff-gesture` (measured cast seconds), `opener-unknown-line` (every ground's opener is an arena Debuff line). `f10-stamina-drain-row` was closed by slice h1: `TryStaminaDrain` reads the picker's rows. Evidence: `FightDebuffsTests`, `FightPickerTests` (`A_band_mage_scores_and_picks_the_vulnerability_at_its_own_level...`, `A_vulnerability_the_book_lacks_is_skipped_by_name_once...`), `FightScenarioTests` (the appraisal on the belt, the no-health class named once, the measured seconds) and `FightDebuffsDatTests` (Exhaustive, over the dats). The band-only rows are re-placed on items 3, 6 and 11 (section 9).

## 74. The travel file (M6 item 4 t1, t3a, t4b, f2; D50, D51; DoD 5)

- The ladder's Temple 20-40 rung is labelled `town-network:neydisa-castle` (`ladder/war-mage.json`, line 236). The data routes it by New Colier; M6 4 r1 relabels it to `walk:new-colier` (TODO(m6-ladder-routes) closed).

## 82. The quest files (M6 5 Q6a; D54, D57)

- `QuestCatalogSqlTests` (exhaustive) checks each wcid and name; each NPC's placement for the go step; the turn-in set's reply, Give (stack 1) and XP (AwardXP 2, AwardNoShareXP 62, AwardLevelProportionalXP 49 with max and percent); the kill target's KillQuest string, the giver's SetQuestCompletions that arms it, and the quest row's max solves equal to count; the Wait stamp's or the pickup quest's min_Delta equal to the timer; the carrier's create list (destination Contain, stack = count); the ground's profile lists the carrier or target; the level from the entry portal; the quest start at the gem's arrival; a step of an unknown shape fails. A bit(1) column of the dump parses as the raw byte.

## 83. The autopilot's tusk errand and the headless Yes/No (M6 5 Q5, D58)

**Tests (Q5).** `TrophyQuestTests` (the rule, over scripted ACE), `AutopilotConfirmTests` and `ServerConfirmationAutomationTests`. `TrophyLiveTests` (Throwaway on test-tools, D62) proves the turn-in on a granted tusk from Holtburg and the hunt-until from the Burrow by play; neither proves the autopilot's own call, which is gate A's on Winnie.

## 84. The death on the ladder (M6 6 C1, C2, D, H, R1G; D67, D69; M5 D141)

**The loopback (H).** `tests/Lifestone.Loopback.Tests/Session/LowRungDeathLiveTests.cs` (the Throwaway on test-tools, never Winnie, D10). Its stand-in journey wields the pack's caster first (`m6-quest-loopbacks-wield`, the bind's tie needs one). Case (a): holtburg-outskirts at level 6, `deaths=1 route=walk corpse_recovered=none-needed vitae_grants=0 rebuffed=yes rearm=none`, then the fight with kills of at least 1. Case (b): tusker-burrow at level 12, report-only (D27), printing `route=rung-change`, `corpse_recovered`, the items back and the corpse arrival and range lines (`m4-corpse-run-range`). The first round's results and their fixes are in `docs/milestones/m6-plan.md` section 8's item 6 record.

## 86. The fight's walk seam, its users, and the station's fight-back (M6 6 B1, B2, I; D68; M5 D88)

Tests: `FightScenarioTests.WalkTo` (9 cases), `FightWalkSeamTests`.

## 87. The run-time task and the job menu (M6 6 MA, MB, MC, MD1; D64, D65; M5 D145)

**Tests.** `AutopilotJobsTests` (17), `AutopilotTaskTests` (14), `AutomationMenuTests`, `AutopilotHostTests.Controls.cs` (3).

## 89. The connection: the orphaned login and the reconnect (M6 6 MH; m5-8-orphaned-login)

**Tests.** `AutopilotOrphanTests` (seam tests), the seven play-check rows.

## 90. The level-up spend and the health floor (M6 7 R; the owner's correction)

**The numbers (base health, no buff; `ClimberHealthRuleTests` pins them).** Max health before to after the floor: level 5, 9 to 17; 10, 16 to 41; 15, 29 to 71; 20, 46 to 80; 30, 84 to 132 (section 100 has the outskirts' amendment). The shares alone gave the "before" column. War Magic falls at most 10 points over the whole climb (level 10: 109 to 103), and a 95% bolt arrives one to four levels later at a few levels (16, 27-28, 42-44, 67-70, 123). The kill-speed cost is small, because experience grows faster than the health ranks cost.

## 91. Spells are the armor: the protective lines in the plan (M6 7 X; r2b)

**Life Magic and Creature Enchantment shares are unchanged.** III at level 10 would take about 40,000 experience out of War and the health floor, and the owner's correction put health first (section 90). The next line that costs no experience is Life Magic Mastery Self I (50 pyreals, 15 mana, +10 Life), three levels earlier for III. It is not in the plan yet (`m6-climber-mastery-lines`, item 10).

## 92. The dance and the rest before the next pull (M6 7 AB, AD, C; section 7 D74, D75)

**The rate (the model, not a measure yet).** Kills an hour is 3,600 over the larger of the busy seconds a kill and its mana over the regeneration. At level 10 in the Burrow a kill takes about 59 mana (95 health at 41 a bolt, a hit chance of 0.8, about 1.4 Heal Self I) and about 32 busy seconds; with the rest that is 15 kills an hour and 30,500 XP an hour, 86% of the time at rest. The outskirts measured 53,700 to 72,800 XP an hour at the same level. With the dance and the rest the Burrow models at about 80,500 XP an hour at level 10, and the Lodge at 15 at 141,500 to 174,700 (unmeasured). The model's weak point is health: a rest ends at both tops, and sitting gives 0.15 health a second, so a rest that starts at 65% health needs about 80 s for health alone. A heal inside the rest would pay about eight to one, which is not done (`m6-rest-heal`, item 10).

**Names.** `m6-climber-rejuvenation` (Rejuvenation Self is not valued for the dance; it looks like it pays, about 300 mana an hour for 60), `m6-rest-heal`, and `m6-dance-outside-fight-net` (`ManaDance.Decide` presses from 25% of the bar with no net check, which loses mana at stamina 13 to 22): all item 10.

## 93. The fight's reactions: refusals, the finishing bolt, the hit wait and the storey crossing (M6 7 K, Y, AA, D)

**The catalog text (outside this slice's files).** `--fight-seconds` reads: a fight with its quota met whose storey crossing is owed and progressing goes on past it, at most twice it.

## 95. The island's via points and danger map (M6 7 Z)

**Live.** The crossing by the via points went ok first try at level 10 (820 m with the hops), then 3 of 3 and 4 of 4 (r3c, r3d, r3f).

## 99. The trip's budget (M6 7 V; section 7 D78)

**Why.** Round 1h: a trip the moment the fight started, for Mana Potion, at 14 coin when five cost 1,148. One trip spent 9,907 on 198 items at level 10, and the climber came back across the island with nothing bought.

## 100. The ladder as measured (M6 7 AC; section 7 D76)

**The outskirts' health (AC's amendment).** The outskirts' `road_hitter` is the Male Tusker (DVal 25, Strength 170, hit 36), so its floor is the Lodge's 72 under the same 30% pay limit, and the climber arrives at 15 ready. Health and War Magic by level (before to after the floor): 5, 9 to 17 and 79 to 75; 10, 16 to 41 and 109 to 103; 14, 26 to 65 and 134 to 126; 15, 29 to 71 and 139 to 131. The 72 is not paid inside 5 to 14 (the pay limit binds, at 63 at level 14), and the Lodge pays it by 16.

**The Lodge (15 to 21).** War Magic 134 to 168, Flame Bolt II to III, reached by the hub route (section 94).

**The tusk (D58).** `tusk-female`'s ground is no rung's ground now, so the fight does not want its tusk (100,000 XP). The Burrow's Female Tusker tusk is re-placed to item 9's round. `tusk-male` (carrier 22597, tusk 22427, 200,000 XP, a 20-hour timer, ground `tusker-lodge`) is on the Lodge rung and is wanted only while due. At level 15 without Lifestone Recall the call is `from=ground`; at 16 with Recall it is `from=home`.

**The numbers behind it.** At level 10 the Burrow models at about 30,500 XP an hour without the dance and the rest, and the outskirts measured 53,700 to 72,800. With the dance and the rest the Burrow models at about 80,500 (section 92), so the proposal keeps the Burrow for its tusk only if the live rest is slower than the model. Level 10 to 15 is 271,181 XP: 3.7 to 5.0 hours on the outskirts. The ladder's kill-rate floor for the outskirts is 30 an hour (report-only: `under_floor=` acts on nothing).

**The tests (each moved for this reason; none deleted).** `LadderTests` (no `burrow` rung; band edges 10 and 14 now the outskirts; no rung has a road hitter, the loader still reads the field); `SpellPlanTests` (level 10 at 109, 103 with the road floor; the Lodge's text at 15); `ClimberHealthRuleTests`; `XpSpendRuleTests` (harness climber at level 15); `LadderLineTests` (move-on at 15); `GearKitTests`; `TrophyQuestTests`; `ScrivenerLearnTests` (the protection lines on the Lodge at 15, plus one test pinning the outskirts to Armor only, `TODO(m6-outskirts-damage-types)`); `ClimbScriptTests` (`rung_changes=`).

## 101. The skills row (M6 7 S)

**The proof.** `GameSkillsTabTests.A_mouse_click_on_a_skill_row_selects_it_and_a_second_click_clears_it`; play-checks `skills-tab-row-click-selects-the-skill` and `attributes-tab-row-click-selects-the-attribute`. The live raise on the Throwaway at 09:54: `raise_check skill=36 ranks_before=5 ranks_after=6 ok=yes` (`--live-raise-check`, with `ListPressGuard`). Closed.

## 114. Every armour line on her armour (M6 item 14; `m6-banes`)

**Lines to look for.** `learn: plan: rung <key> level <n>: <Line> IV (<id>): due: ... level V burns a Gold Scarab 687 no vendor of this ground's trips sells ...`; at home the buff station's verdict with the six after her two (`levels=...,Impen:IV,BludB:IV,PierceB:IV,BladeB:IV,LightB:IV,FlameB:IV,FrostB:IV,AcidB:IV`) and `<Line>: 10 pieces enchanted, each ends 1800 s after the cast's UseDone`; in the ground the six `the pass at home casts it (m6-banes)` lines, then `buff refresh: hard:` for Impenetrability and Bludgeon Bane alone.

## 119. The fight's fills: what pays (M6 heal spend)

**The finding.** The simulator plays her fight by the client's own rules (`tools\fight-sim.ps1 matchup`, [fight-sim.md](fight-sim.md),
"With her heals"). Against the Tusker Retreat's six (`--pack "11x3,22510x2,236x1"`) at run 5's level-10 bars, the vitals policy's fills
cost her 387 mana and 60.5 s a fight, against 166 mana and 27.9 s with only the emergency's heals (the means of four runs of 2,000 fights).
The trace (`--trace`) showed three causes. With six on her the policy topped up every vital whose whole give fitted (13 presses, 13 stamina
drains and 7 health drains in the first fight), every second of it under all six, and the health those seconds cost came back as more
drains. Drain Health Other IV, which Winnie's Life Magic casts at 14% (the simulator's `her means` line), was priced as if it always landed,
and the health top-up chose it because its small give fitted first (five fizzles in a row in one traced fight). And at a bar of 63 stamina
with no Mana Conversion, a stamina drain was valued at a full bar's press rate, so under the mana floor it ran a loop that gave nothing: a
drain and two presses cost 40 mana and gave 41.

## 120. The fight's attacker and its line (M6 fight targeting; `m6-blow-unpinned`, `m6-line-first`, `m6-shot-drop-place`)

**The finding.** Run 9's live log (`cache/m6/sprint/run9/step3-levelup.log`, 2026-11-20 19:51:11 to 2026-11-21 04:58:57 UTC, the
Tusker Quarters) holds 355 `m6-life-through: ... cannot be reached by the bolt` decisions at Tusker Slaves: 339 Harm Other VI and 16 Drain
Health Other. Two causes, read from the log (the counts are `grep` over that window):

- **The far ones (253 decisions, "no clear line from here").** They went at 32 Slaves 9.6 to 32.7 m off. Each of the 32 was first made an
  attacker by a damage notice (`self-defence: Tusker Slave 0x... attacked (damage notice)`), none by a swing order, and no movement order
  stuck to her (`m6-live-position: wire: ... sticky=` her guid) came from the Slave in the 10 s before any of the 253. A damage or evasion
  notice names its attacker by name alone; with no swing order of that name in the last 3 s (`FightScenario.SwingBlowSeconds`) the fight
  took the nearest living creature of the name, and on that ground the nearest Slave was often one on a ledge or a lower floor.
- **The near ones (102 decisions, "the shot rule dropped it: its bolts came to nothing").** Every one of the window's 12 shot drops was
  made by the shot check before the cast (`shot drop: ... the shot is blocked`; 0 by wasted casts), with the Slave 3.9 to 21.5 m off by the
  `decide:` line before it, and no bolt was sent. The drop stood 120 s whatever either moved (`ShotLedger.DropSeconds`), and the pick asked
  the life rule for a dropped attacker before the close rule (`ShotLedger.CloseMetres`, 3 m) could take the drop back: the Harm Other
  decisions at them came 1.7 to 11.7 m off. Tusker Slave 0x80006269: dropped 02:11:56.966 at 5 m with her at 0x5B4A01FE
  [129.9 -52.3 -10.3]; harmed 3.8 m off from 02:13:49.112 with her at [129.2 -53.9 -11.3] (the `m6-live-position` lines of 02:13:44 to
  02:13:49), so she had moved 2.0 m from where the drop was measured; the drop's time ended 02:13:59.710, and the Flame Bolt VI sent at 02:14:03.095 hit
  for 126 (02:14:05.558).
- **The move for a line never ran.** In self-defence's step the life rule came first whenever Harm Other was known, in range and paid for,
  so the sidestep and the walk to a spot with a line (`SidestepSpot`, `WalkToSpot`) logged 0 decisions in the window.

**Tests.** `FightScenarioTests.Targeting.cs`, 14 offline tests: the far blow not pinned (5 notices, 0 attackers, no Harm Other); the
blow within reach and the far swing order; the only one of its name; a thrower within its recorded range and a launcher within the cap;
the sidestep and the walk before Harm Other; no walkable path and no spot with a line (the Zefir's case) to Harm Other; two legs with no
line to Harm Other, not the tour's leg; the ledger's three releases and the old rule for a drop with no place; and run 9's near case end to
end (blocked, harmed while the drop holds, then the check again and the bolt). Eight older tests sent a melee notice from creatures that
could not have struck her (two or three Virindi 10 to 14 m off in the storey tests, a second Slave 12 m off in the emergency's); they now
send what such a creature does (a spell line; a swing order before the blow). Two read the sidestep first in their fallback lines.

## 121. The stamina dance: whole gives (M6 stamina dance)

**The finding.** The owner: she seemed to use Revitalize and Stamina to Mana inefficiently. Run 9's log
(`cache/m6/sprint/run9/step3-levelup.log`, 2026-11-20 19:51 to 2026-11-21 04:58 UTC, Qwinnie at levels 53 to 58 in the Tusker
Quarters, the `[ladder]` cycle lines), counted again for this change:

- **Upkeep top-ups.** 272 `[fight] vitals policy` decisions carried an upkeep target, 238 of them a wanted mana over her maximum
  (`upkeep target T (wanted W, over her maximum)`). 89 were "the press toward the target", median give 14 mana at a median 96% of her
  mana (01:37:31 to 01:38:01: Stamina to Mana Self II at 340, 363, 369 and 372 of 375 for 35, 12, 6 and 3). The toward-press took the
  best-priced level with its give cut at the missing mana, so any gap was topped up a cast at a time (ACE cuts a transfer to the missing
  amount and charges the whole cost, `WorldObject_Magic.cs` 737-746 @95ef426d).
- **Revitalize into a full bar.** Of the fight's 204 Revitalize Self VI (`[fight] mana: revitalize:`, each followed by ACE's "You cast
  Revitalize Self VI and restore N points of your stamina"), 101 were cast from 80 to 90% of her stamina and restored 51.0 each, of a
  roll of 80 to 160 (`BuffStatMods.Revitalize`; ACE cuts a boost at the maximum, `HandleCastSpell_Boost`, `WorldObject_Magic.cs` 474).
  The refill (`ManaOrder.TryRefill`) casts the highest payable level whenever the stamina is under `--fight-stamina-full` (90), hooked
  before the bolt in `FightScenario.BoltNeedsMana`.
- **Weaker press levels.** 49 presses of III, IV and V (10, 20, 19) at median stamina shares of 96 to 99%. By the decision line before
  each: 30 (IV 18, V 12) were the policy's "the press's whole give fits", 5 the upkeep's, 1 the mana floor's, and 13 came after the
  policy's bolt, from the mana order's own dance. At a full bar the ladder's self table (IV 2.94 s, VI 3.78 s) made IV cheaper a point
  than VI (20:38:50: IV for 200 at 133 of 369 mana, where VI's 252 did not fit the 236 missing). Their stamina was priced at 0 (no
  stamina drain's source in reach: `prices ... stamina 0`).
- **The buff reserve.** 20 reserve dances, mean give 100.3 (`[buff] reserve dance: mana A -> B`), each cut at her maximum (19:58:30:
  Stamina to Mana Self VI's whole give from 348 stamina cut to the 107 missing). Then 20 of the pass's 29 Revitalizes were V (18) or III
  (2): the pass kept the next line's ceiling (240 for Piercing Bane VI) and the 60 reserve, which left 68 of 368 for a level, and VI
  costs 70.

**Against the study.** The III to V presses from a full bar came mostly from the table, not from stamina priced at 0: at a full bar IV
to VI each take half the bar (their proportion is 0.5, `BuffStatMods.StaminaToMana`), and IV's 2.94 s made it the best-priced at its
whole give; 13 of the 49 were the mana order's dance, which this change does not touch. The stamina's price decides from a half bar and in
the floor's cut gives (`StaminaDanceWholeGivesTests`: at 200 of 349 stamina under the floor, II priced at 0, VI at the refill's). The
simulator's note "Revitalize (the climber's policy never casts it)" was wrong about the live fight: the policy does not cast it, but
the refill does (204 in run 9); the note now says so. The counts here differ a little from the study's (a median give of 14 at 96% for
its 16 at 94%; 101 Revitalizes for 100; 20 reserve dances giving 100.3 for 25 giving 110; 20 pass Revitalizes for 21); its seconds and
mana totals for each habit were not counted again.

## 122. A walk to a person arrives at reach (M6 sprint; `m6-vendor-reach`)

**The finding.** Run 10 (`cache/m6/sprint/run10/step3-levelup.log`, 2026-11-21 07:17:25 to 07:18:33 UTC): the learn trip's walk
to the Grand Master Scrivener of Item Magic in Stonehold was an object goal, 0x764D503D within 3.0 m (his UseRadius: weenie 20212's
`weenie_properties_float` type 54) of (103.80, 60.70) in his room 0x64D50135. It pressed into his body for 12 stuck rungs in
0x64D50133, about 1 m from him (07:17:47.769: [104.749 60.982], 0.99 m). Then it ended Blocked, "stuck after 3 plans and 12 rungs",
and the station skipped him: she went home without Aura of Blood Drinker Self VI and Aura of Heart Seeker Self VI. The same leg
ended Blocked in run 6 (2026-11-20 10:18:04 and 13:58:20 UTC) and in run 9 (19:53:47 UTC, and 2026-11-21 00:04:39 UTC).

The cause: `NavRunner.CheckArrival` (master 53f22e16, `NavRunner.cs` 1894) let an object goal that names an indoor cell arrive only
with her body in that room. That rule is M4 P5b F1's guard against an arrival through a wall from the street. The room graph knows no
bodies (`TODO(m6-npc-indoor-bodies)`), so the route ran to his own point. His body stands at the edge of his room and held her in the
next cell. The test ran every step, before the rungs, and each step it found her inside the range but in the wrong cell. Run 6's walk
to the Foci of Artifice seller (`HoltburgScrivenerWalkDatTests`) was the same fault in Holtburg's front room 0xA9B30100. His
catalog stop worked round it.

## 123. The dance before running on (M6 the dance before running on)

**The finding.** The owner, 2026-11-21: on a run she refills her stamina and mana before she runs on. Run 10's log
(`cache/m6/sprint/run10/step3-levelup.log`, UTC 2026-11-21, the run leg from the Facility Hub's Barracks drop to the Tusker Armory's
entry front, 343 m): the leg began at 07:27:07.968 at health 245/245 and mana 379/379. Fight-back 1 ended at 07:29:07.550 at mana 196,
with three Stinging Chitticks 25.7 to 28.0 m off left to the run past (`passing`). The crossing's measure asked for the dance to her
maximum, and the vitals guard's race at 07:29:02.916 read `winning`: health 192 rising 3.1/s, and the heal she can sustain, 12.6/s,
against the incoming 3.9/s. At 07:29:09.515 the walk dance refused: a chittick 25.5 m off had stung her 1.1 s before. The old lull test
(`TravelLeg.DanceInTheLull`, `AttackerOnHer`) counts any creature heard attacking within 10 s inside 40 m, so `no lull, no dance`, and
the dance was then read again only at the next walk stop. The chat damage lines show no hit on her from 07:29:09.726 to 07:29:46.275
(36.5 s). The next stop was fight-back 2 (a Tusker Guard, 24 m from the portal), at mana 211.

**The tests** (`RungChangeTests.DanceBeforeRunningOn.cs` over the rung rig's walk dance; the race is run 10's line at 07:29:02.916 or a
lost one, `LosingRace.Decide`). (a) Stings of 2 and 1 points from 25 m with the race held: she dances before the walk goes on, the
stings never stop the dance, and the chittick is not bolted in it. An attacker biting from 3 m, or a race that is not held: the walk goes
on with no dance. (b) A lull 3 s after the last hit (the rig has no dats: the 2.75 s fallback) stops the walk for the owed dance; with
the race not held, the dance waits until just past the old lull. (c) A Tusker Slave that reaches her at 3 m in the dance is fought back,
and the dance resumes. `AutopilotDanceRaceTests`: the autopilot wires the race, and it is not read outside travel.

## 124. One target at a time (M6 one target; `FightScenario.OneTarget.cs`)

**Tests:** `FightScenarioTests.OneTarget.cs`:
- two attackers with her target at 6 %: six bolts, all at it, a hold while each is in flight, then the other, never back;
- a passive target and an attacker: the attacker at once;
- after a kill: the kill order's first, not the nearest;
- the fold itself;
- the emergency drain at the fullest, and the bolts staying on her target.

**2026-12-07, her damage lines on her cast's own target (`TODO(m6-dealt-by-name)` closed).** The owner saw the climber
open with the vulnerability only on tuskers far off. Dora at level 55 in the Tusker Barracks
(`cache/dora/barracks-55-vulns/game-console.txt`, the first `decide:` line on each Tusker Guard): within 5 m, 66 of 66
guards read at full health got Fire Vulnerability Other VI first, and 3 of 41 read under full. 22 of those 41 read 1 % to
69 % "modelled" on a guard she had never cast at, which is the last damage line of the guard beside it, put on the nearer
of the name (04:57:32.753, "You incinerate Tusker Guard for 262 points", went on 0x800019C8 at 34 %, the server's push of
0.35 for 0x80002480 just after; 0x800019C8 read 68 % pushed after its own first bolt). They bolted (15) or threw Flame
Streak VI as a finisher (7). 18 of the other 19 had been drained by her heals first. Qwinnie to level 60
(`cache/m6/sprint/run-fresh-m6r5/one-window.log`) shows the same on 241 of 1,723 Tusker Guards and 152 of 967 Tusker
Redeemers. **Test:** `FightScenarioTests.DealtByName.cs`, a guard 12 m off behind a wall while she kills one 28 m off,
the lines before and after the cast's confirmation: before, all five lines (200) went on it and it got no vulnerability.

## 125. The Barracks from 40, the Armory from 50 (M6 barracks and armory)

**Tests:**

- `BarracksArmoryRungTests`:
  - the Barracks at 40 to 49 and the Armory from 50, with the gates met and held back by name with them shut;
  - her own V and VI without the bot;
  - run 6's lines at 40 and 50;
  - the trophy grounds through the rung grounds and alternates (the Quarters' Slave Tusk among them);
  - the kill task's gate.
- Moved to the new rungs: `LadderTests`, `LadderBandsTests`, `AbodeGateTests`, `ArmoryLadderTests`, `LadderKillTaskTests`,
  `KillTaskLadderTests`, `LadderTrialTests`, `LadderLineTests`, `ClimberHealthRuleTests`, `SpellPlanTests`, `ApproachCostTests`,
  `RetreatAttackersTests`, `RungGateArmourTests`, `VitaeBurnTests`, `ArmoryKitTests`, `HoldingKitTests`, `LevelingAuditTests`,
  `RedoubtRungTests` and the others that read a rung by key.

## 126. A drain as an attack only when it fits (M6 drain fits; `FightPicker.DrainWholeGive`)

**Tests.** `FightPickerTests`: `M6_drain_fits_at_230_of_245_the_bolt_goes_not_Vitality_Siphon_VII_run_11` (the cut drain's score still
beats the bolt; its whole give of 56, and VI's 68, are over the 15 missing; the bolt; the decide line's numbers; run 11's 219 of 245 at
15:02:12, give 42 over 26: the bolt), `M6_drain_fits_a_missing_health_that_holds_the_whole_give_takes_the_drain` (56, 65 and 95
missing: Vitality Siphon, Vitality Siphon, VI), `M6_drain_fits_reads_the_targets_drain_resistance_...`, and
`The_measured_rates_move_the_pick` set at a quarter-health Slave whose whole give of 30 fits her 40 missing (at the full Slave the drain
waits however dear the heal). `FightScenarioTests.DrainFits.cs`: the life-through still drains a Crimsonback behind the torch with
Drain Health Other I's whole give of 56 over her 30 missing. `FightF16Tests`: the emergency at 93 of 170 still casts Drain Health
Other II, whose whole give of 80 is over her 77 missing. The default suite on the change: the client project 15,102 passed, 4 skipped,
3 failed, each the timing kind and each passing alone (`NavTileDatTests` Holtburg, `PathPlannerTests` 1 km, `HubFirstPlanDatTests`);
the other four projects pass.

## 127. No walk inside an action (M6 sprint; `m6-walk-after-action`, `m6-sight-one-read`)

**Tests:** `FightScenarioTests.WalkAfterAction.cs`:
- a walk asked inside a read's chain (the learn at 2.25 s, the UseDone at 3.0 s) begins only after the UseDone, then at once, with no leg
  begun under an action and no rung;
- a walk asked inside a pick-up's chain waits for the Inventory lane's hold, then begins;
- a walk asked with no action under way starts in the frame it is asked;
- a line that reads clear mid-leg and blocked once the leg is dropped: one drop, one leg, and the cast at the creature the sight saw.

With the fixes switched off, the first, second and fourth fail. The fake walk's legs begun under an action stick, as live. The rig's
scroll answers are a script.

## 128. Turning on the run (M6 sprint walking; `NavRunner.Arcs.cs`)

The owner asked on 2026-11-21 for an end to the stops to turn and the stop-start walking. A study of the sprint's runs 6, 9, 10 and 11 found three faults in the steering.

**Tests:**

- `TurnOnTheRunTests`: a dungeon doorway's walk with no flicker; the stop zone at a 141 ms frame with no flicker; no arc without the physics; one runner's two legs each counted alone;
- `TurnOnTheRunDatTests`: the Town Network's 0x0143 to 0x0126, whose D134 corner is run round with the arcs on (`stops=0`, and 1 with them off); to 0x0176 the arcs are blocked, and she stands and turns, logged.

## 129. The quest's person and the refresh's walk (M6 sprint; `m6-quest-person-reach`, `m6-refresh-walk-gate`)

These are two faults of walking in fits and starts, both found in runs 6, 9, 10 and 11 (`cache/m6/sprint/run{6,9,10,11}/`).

**The evidence** (`LinShoichiReachDatTests`: the retail dats, Lin from the headless streamer, and his body in the walker's physics as the server object it is live):

| Walk | Result |
|---|---|
| From her first stuck rung (14:45:10.050, 0.97 m from him), the live request (no person) | Blocked after 33.8 s, 3 plans, 12 rungs, as live |
| The same walk, given its person | Arrived after 0.02 s, `goal-room` at 0.97 m, 0 rungs |
| From her first touch (14:45:08.350), the person never found | Arrived after 0.87 s, on the contact (the goal still the point) |
| From past his street door (14:45:03.001), he comes into view after 1 s | Arrived after 9.25 s, `goal-room` at 1.49 m, 0 rungs; cylinder distance 0.13 m, under ACE's 2.8 m |

`QuestStationPersonTests`: the request carries the person when he is out of view, and the lookup finds him once he is in view. A person in view is an object goal
from the start, with no person.

**The tests** (`FightRefreshWalkGateTests`, over the scripted caster). The first is run 9's shape: Impenetrability under the 30 s floor, the way out armed, the
mana 60 under the guard's need with no fill to be had, and a Tusker Slave 35 m off, inside the 40 m reach and outside the bolt's 30 m. In 20 s the walk is
dropped 0 times (master's code drops it 20 times), there is one walk, and there is one `walk goes on` line. In the second the mana is 50 over the need: there is
one drop, and the pass began 0.1 s later. In the third the tusker leaves the reach: there is one drop, then the recast.

The default suite (`Category!=Loopback&Tier!=Soak`): 18,680 tests, 3 failed, 0 warnings. The 3 were the known timing tests: `NavTileDatTests`' Holtburg tile,
one case of `PathPlannerTests`' 1 km plan and `HubFirstPlanDatTests`' Facility Hub worker. Each passed when run alone.

## 130. Every solid object is a body (M6 sprint; `m6-solid-objects`; closes `TODO(m6-npc-indoor-bodies)`)

The owner (2026-11-21) saw her run into objects that should be solid, and asked for every object type to be checked: is it walkable or not. She must never be
unaware of a person, a sign or a tree.

**Tests.** `SolidObjectBodyTests` (the rule, the room graph going the other way round a person in a doorway, a walk in rooms that never enters the disc and
arrives, the real shapes from the dats) and `NpcBodyTests` (a solid item and a sign are bodies now; an ethereal item and an object with no Setup are not).

## 131. The roll's Alchemy is bought (M6 sprint; `m6-roll-push`; completes the M6 audit's fix 10)

**What happened** (run 12, 2026-11-21, `lifestone.log`). At 19:57:22 UTC, at level 65, the credit order trained Alchemy (credits 7 -> 1). The same call's roll
line read `Alchemy 115 against 150: chance 0.259: buy first: ranks 0 -> 82 (skill 197, chance 0.804) for 365,539, in reach ...`, and the walk then raised Self.
At 20:53:19, 20:53:35 and 21:03:58, at level 66, it read `ranks 0 -> 81 ... for 342,089, in reach ...`. No Alchemy raise followed any of the four, and the
shard's Alchemy row (`biota_properties_skill`, type 38) held 0 ranks after them. The errand had said at 19:42:37 that it waits for its roll.

**Why.** `RecipeSpend.Push` returned the push and `XpSpendRule` gave it to `MageSpendingPlanner.Compute` as a share push. A share push lands only on a stat
inside a share (the share loop's `FindIndex`, then `continue`), and no share of the climber holds Alchemy. Planned, it would still have been passed over by the
walk as off the named list (`MageTemplate.OnClimberList`), whose one exception was the Arcane Lore rule's target. The audit's test priced the push
(`LevelingAuditDatTests`); no test walked it.

**Tests.** `RecipeSpendWalkTests`, on `LoreSpendTests`' rig (the scripted ACE, the rising table, every stat at the plan of her total, Alchemy trained with no
rank): ten points short, the walk sends the ten Alchemy raises first (1,500), each named for the roll, none passed over as off the list; at the floor it buys
none. With the old push and walk the same test sees no Alchemy raise at all, as the live run did.

**The wield by 55** (the owner's ruling of 2026-11-25; `m6/wand-55`). The job file's band moved from 65 to 55 and gained `ladder.wield` (46128, War
Magic, 290). The first version bought War Magic ranks alone before the shares; the projection then fell short at 55 (base 286), because the shares that paid
for them took Focus and Self from 211 to 188. The buy now takes the cheapest of a War Magic rank and two ranks each of Focus and Self, and holds all three as
targets.

The projection (`WieldSpendTests`, the retail dats; old is the shares alone, `SpellPlan.SharesWarBase` under the rung rule):

| Level | 49 | 50 | 51 | 52 | 53 | 54 | 55 | 56 to 64 | 65 |
|---|---|---|---|---|---|---|---|---|---|
| Old base War Magic | 265 | 267 | 268 | 270 | 272 | 273 | 275 | 275 to 288 | 290 |
| New base War Magic | 265 | 267 | 273 | 278 | 281 | 287 | 290 | 291 | 291 |
| War Magic ranks, old to new | 153 | 154 | 155 to 159 | 156 to 163 | 157 to 166 | 158 to 171 | 159 to 174 | 159 to 174 .. 168 to 170 | 169 |
| Experience over the shares on War Magic | 0 | 0 | 2,628,417 | 6,125,089 | 9,471,127 | 17,518,412 | 23,447,866 | 23,447,866 .. 3,593,611 | 0 |

The simulator (`toolsight-sim.ps1 matchup <wcid> --set "<the sheet>"`, the projected sheets from `WieldSpendTests.The_projected_sheets_for_the_simulator`;
the rung's hitter: the Abode's Tusker Redeemer 22520 at 30, the Barracks' Tusker Guard 1629 at 40, the Armory's Armored Tusker 11540 from 50; every rung's
pack is 1). The sheets of 30, 40 and 50 are the same under both spends. Each figure is "with her heals": she dies / runs out of mana, in % of 2,000 fights.

| Level | Sheet, old -> new (base War, Life, Mana Conversion; Focus/Self; health) | 1 to 3 on her | 4 | 5 | 6 |
|---|---|---|---|---|---|
| 30 | 203, 202, 135; 174; 109 (both) | 0 / 0 | 0 / 0 | 0 / 0 | 0 / 0 |
| 40 | 237, 237, 159; 192; 136 (both) | 0 / 0 | 0 / 0 | 0 / 0 | 0 / 0 |
| 50 | 267, 267, 178; 206/205; 157 (both) | 0 / 0 | 1.0 / 0 | 11.9 / 0.5 | 60.8 / 2.5 |
| 53 old | 272, 272, 183; 209; 162 | 0 / 0 | 0.5 / 0 | 6.6 / 0.3 | 43.2 / 5.6 |
| 53 new | 281, 270, 173; 210; 162 | 0 / 0 | 0.4 / 0.1 | 6.4 / 1.1 | 47.4 / 10.5 |
| 55 old | 275, 274, 185; 211; 166 | 0 / 0 | 0.4 / 0 | 4.5 / 0.4 | 34.9 / 4.4 |
| 55 new | 290, 268, 172; 212; 166 | 0 / 0 | 0.3 / 0 | 4.8 / 0.7 | 40.8 / 10.1 |
| 60 old | 282, 281, 192; 217/216; 173 | 0 / 0 | 0.3 / 0 | 2.5 / 0.1 | 19.9 / 1.1 |
| 60 new | 291, 281, 184; 217; 173 | 0 / 0 | 0.3 / 0 | 2.6 / 0 | 20.2 / 2.5 |

No count at which she dies under the new spend shows 0 % under the old. At five and six on her the new spend dies up to 5.9 points more (55, six on her) and runs out
of mana up to 5.7 points more, from the Mana Conversion it gives up; one on her clears faster (55: 11.3 s against 12.4 s; all in with her heals 21.93 M an hour
against 20.53). The `--set` caveats: her saved Endurance starts at 100, so the 30 and 40 sheets could not go under it (75 and 94 asked), the same under both
spends; the vitals are set as maxima with her saved enchantments in.

## 140. A race is lost only before the kills (M6 the race against the kills; `LosingRace.Decide`)

**The six replays** (the logged numbers; the line is the incoming x 4.45 + the largest hit):

| Leave | Health | Net loss | Above the line | Kills | Now |
|---|---|---|---|---|---|
| run 10 09:02:21 | 149/245 | 2.5/s | 34.0 s | 233.6 s (11 Reapers) | leaves |
| run 10 09:14:23 | 178/245 | 7.4/s | 8.0 s | 80.0 s | leaves; death risk too (7.1 s against 7.2) |
| run 10 09:24:50 | 145/245 | 6.9/s | 9.1 s | 123.5 s | leaves; death risk too (8.2 s against 8.5) |
| run 12 18:43:40 | 139/250 | 1.4/s | 52.3 s | 71.4 s derived (one resisted bolt halves the Ravagers' share); 54.7 s at a 2.7 s bolt | leaves |
| run 12 18:48:21 | 134/250 | 1.4/s | 48.8 s | 48.5 s | holds, heal first; on the edge: a heal 0.1/s lower leaves |
| run 12 20:49:29 | 143/254 | 0.4/s | 143.7 s | 49.5 s | holds, heal first, then fights back |

**The tests.** `LosingRaceTests`: the 20:49 case holds, heals first and then fights back; the 18:48 case holds on its edge; the run 10 cases and 18:43 leave;
the empty-mana case leaves; the guard reads a heal the reserve refuses as no heal paid. The 06:17 replay and the 10:42 golems state their new verdicts. The
default suite (`Category!=Loopback&Tier!=Soak`): 18,723 tests, 2 failed, 9 skipped, 0 warnings. The 2 were the known timing tests, `HubFirstPlanDatTests`'
Facility Hub and Town Network legs; each passed when run alone.

## 141. Loot in a fight-back on her own ground (M6 sprint; `m6-fightback-loot`, `m6-empty-pass`)

**Tests:**

- `FightBackLootTests` (the scripted ACE of `AutopilotRig`):
  - a fight-back for the buff state on her ground: its fight's loot is never held, with one check-before line; with the rule switched off, held as live;
  - one that steps off the ground's cells mid-fight: it looted until then, then the loot is held, with one line each;
  - one for the recovery home on the ground (the travel state, the 2026-11-14 shape): still held;
  - a climber in her fight with every wanted line standing learns a spell of no line: one `settled` line, no `pass-owed` stop, the same fight, no buff station; switched off, the fight stops for the pass and the buff state runs;
  - the same with the armour memory not seeded: the count is in doubt, so the pass is owed and the fight stops for it.
- `BuffCyclePassCastsTests` (the scripted caster): the read names the lines the pass then casts, in its order, a line standing at level IV under the rule's level among them. After the pass it reads none, and a pass begun then
  casts none. Inside the margin it reads the lines the re-buff driver reads. Only a changed book's pass with 0 to cast settles.

With the rules switched off in the source (the loot rule's `stays` forced false, `PassSettles` forced to return false), the first, second, fourth and fifth fail. The recovery's test and the three `BuffCyclePassCastsTests`
pass either way. The classes that cover the changed files (`Session.Autopilot.*`, `Session.Mage.BuffCycle*`, `FightScenarioTests`): 2,085 passed, 0 failed.

## 142. Armour lines under fire (M6 sprint; `m6-armour-recast`)

**The simulator** (`pwsh -File tools\fight-sim.ps1`, 2026-11-21, her save at level 64, sprint 12's):

| Command | Output |
|---|---|
| `her` | health 173/252, stamina 223/384, mana 369/387; Item Enchantment 247 / 313; Mana Conversion 197 / 261; 16 items wielded; "her Mana Conversion x1.128" with her auras in a fight |
| `cast "Impenetrability VI"` | spell 1486, power 250, base mana 60; succeeds 98.8 %; one cast 3.28 s |
| `cast "Bludgeon Bane VI"` | spell 1516: the same |
| `cast 2108` (Brogard's Defiance), `cast 2098` (Tusker's Bane) | power 300, base mana 70; succeeds 71.3 %; one cast 3.35 s; a Platinum scarab |

Run 11's skill was the same 313 (`ItemEnchantment skill 313, chance 0.9880`, 18:25:12.808). From ACE's formulas, her skill as ACE reads it in a fight is
round(261 x 1.128) = 294:

| Level | s1 | s2 | Whole cost | On 9 pieces | On 16 items |
|---|---|---|---|---|---|
| VI | 0.99376 | 0.78918 | 0.00132 | 168 | 252 |
| VII | 0.98687 | 0.45512 | 0.00715 | 196 | 294 |

  - For her the rule is inert: VI comes to 255 against 382, and VII would come to 196 + 87 = 283 once her skill reaches it.

**The tests.**

| Test | What it shows |
|---|---|
| `FightArmourRecastTests`, run 9's shape | Master's price is over her maximum by 3; the line is recast at once, at its worst roll, and the line is still paid after it |
| `FightArmourRecastTests`, run 11's shape | Master's need is one under her maximum. The presses climb, the guard's own number is reached and the line is recast before its lapse, with the policy's target that number |
| `FightArmourRecastTests`, the fit | VII is over her maximum by 3, so Impenetrability V is cast at its worst roll of 120; the fit line and the pass's check after are logged |
| `FightArmourRecastTests`, no hostile | The pass is not capped |
| `BuffCycleGuardCapTests` | A capped one-line pass casts the cap and says so; an uncapped one casts the rule's level, and the cap is not kept |
| `ArmourRecastUpkeepTests` | On run 11's numbers of 18:24:46, master's ceiling of 294 gives the target 381 and no press; the pass's 168 gives the target 255 and "the press reaches the target" |

- **The rig.** The fight tests run over the scripted caster. Its armour cast charges the mana mod on its five leather pieces, as ACE does, not on the wand or on
  the six jewelry pieces these tests add.
- **The mechanism's evidence.** `ArmourRecastUpkeepTests` passes on master too.
- **The old tests.** `FightUpkeepManaTests` and `FightRefreshWalkGateTests` read the new price in their need helpers.
- **The fix off.** With master's `src`, the first three `FightArmourRecastTests` fail with no recast, and their logs read "the need is over her maximum" and
  `EXPIRED under fire`, as live. `BuffCycleGuardCapTests` uses the new parameter and does not compile on master.
- **The fix on.** The 22 test classes that cover the changed files, 588 tests, pass.

## 143. No drink bought while the dance covers her mana (M6 sprint; `m6-drinks-ditched`)

**Tests.** Each fails with the fix switched off (the counters reading the memory, the stop not reading the dance, the ditch's 0 kept as a keep):
8 of 8 failed that way, and all pass with it on.

- `LogisticsCountersTests.DrinksDitched.cs`, run 8's shape on the Quarters with the dance covering her and no resupply run:
  - the Mana Potion line is suspended, and the audit's kit lists no `Mana Potion 0<2`;
  - with Mana Conversion untrained, the line calls its trip again, whatever the memory says, and trained again it is suspended;
  - the dance is read whole once, then 1,000 checks allocate 0 bytes, and a changed input reads it again.
- `LogisticsCountersTests.FullPack.cs`: `M6_14_a_drink_line_calls_no_trip_once_the_stamina_dance_covers_her_mana`, now on the live state.
- `TownStockStopTests.DrinksDitched.cs`, the Burrow's way out with a ditched visit in the memory:
  - with the dance covering her, no hop to Dryreach, no cut-keep line, and one `reason=ditched` line for each tincture;
  - without the dance, the stop buys 12 and 30.
- `PackBudgetTests`: a ditched budget's keeps hold no drink, the drinks are still all sold, and the other keeps stand.
- `ResupplyStationTests.PackRoom`: her live shape with the dance covering her. The visit sells every drink, buys none, logs the check after, and
  leaves no drink keep.

The rigs' dance is `StaminaDanceTests`' level-68 shape (`DrinksDitchedShape`).

## 144. One buff pass on a trip home (M6 sprint; `m6-one-home-pass`)

**Tests:**

- `BuffCycleTests.M6_one_home_pass_a_start_pass_right_after_another_casts_no_line_that_stands_and_names_each_once`: two start passes with the
  autopilot's margin over lines that last 2,700 s.
  - 37 s apart: 0 lines recast, 24 named once (`over the 2400 s`), and the check after reads them up.
  - 1,000 s apart: all 24 recast, as D126 (a).
- `BuffScenarioTests.M6_one_home_pass_the_autopilots_second_station_at_home_casts_no_line_the_first_just_cast`: two new stations on one session with
  the autopilot's options (unattended, the start margin), 37 s apart. The second casts 0 lines and 0 armour lines. The armour lines are read from the
  session's armour memory.
- `BuffCycleStandsByAnotherTests.M6_one_home_pass_a_start_pass_reads_a_line_standing_by_anothers_spell_on_its_margin_as_before`: the bot's Armor Self
  with 2,500 s left is still cast under (over the 2,400 s cap, under the 2,700 s margin). With 3,600 s it is named once, by another's spell.

With the rule switched off (the start pass reads its margin alone), the first test's 37 s case and the second test fail: 24 recast where 0 were
expected. The 1,000 s case and the third test pass either way. The third would fail if the bot's lines took the cap. Run alone, the classes that
drive the cycle pass: `Session.Mage` without the dat tests (2,399), the fight and re-buff classes (698), and the buff, gate recast and bot classes
(287). The lead runs the default suite on the merged branch.

## 145. Loot under fire: churn and lost corpses (M6 sprint; `m6-loot-next-drop`, `corpses_given_up=`)

The owner asked on 2026-11-21 for the loot faults of the sprint's runs to be fixed. A reader's study of runs 9 and 11 (`cache/m6/sprint/fault-review/run{9,11}-faults.md`) ranked them; the numbers here were measured again from the logs
(`cache/m6/sprint/run{9,11}/step3-levelup.log`, UTC), each with its method.

**Tests.**

- `LootNextDropTests`: run 11's 18:22:03 plan leaves the Yoroi Cuirass as the next drop and keeps the Essence and the Cestus; run 11's 15:54:43 and 15:54:51 corpses end with the same pack in 3 takes and 2 drops, where master's
  rule makes 4 and 3; where the slots bind, a find whose value would be the lowest is left and a better one is swapped in; with room to spare, on the cycle's first sell loot and for a great cantrip, the rule takes what master did.
- `HourLoadTests`: the over-the-line swap keeps its order with a lower piece left in the pack, and leaves the platter when it would be the lowest.
- `FightScenarioTests.GivenUp`: a put-off corpse is counted given up while queued and once its window passes; a fight that loots every corpse writes no field; two kills held unlooked to the fight's end are counted
  (`loot_left_unlooked=2`); the ladder line carries `corpses_given_up=` before `corpses_lost=`. Three loot-field expectations in `FightScenarioTests` and `FightScenarioTests.LootBusy` gained the new group.

The 25 new and changed tests pass. With the rule and the count switched off, 6 fail: three of `LootNextDropTests`, `HourLoadTests`' platter, and the two given-up counts. The guard test passes both ways. The affected classes
(`FightScenarioTests`, `HourLoadTests`, `CantripRoomTests`, the `MageLoot*`, `PackRoom*` and `SoakLine*` tests and `Session.Autopilot`) ran 2,074 tests: 0 failed, 0 warnings.

## 146. The field's wear pick and the great cantrip it would take off (M6 sprint; `m6-gear-lore`)

On 2026-11-21 the owner asked for a fix to the loot step's swap of a lit great cantrip for a dark one. The log is run 10's (`cache/m6/sprint/run10/step3-levelup.log`, UTC). The item rows come from read-only SELECTs
of `ace_shard` (the last save). The activation rule is ACE's at 95ef426d.

**`WearWhatWorksTests.GearLore`** builds run 10's set in the wardrobe rig, with her Arcane Lore at 275:

- the worn Shoes cast Major Endurance, either lit or able to light;
- the worn pauldrons cast a second Major Endurance;
- the find in her pack has armour 800 against the Shoes' 100 and casts Major Focus.

The cases:

- At ItemDifficulty 300, a judge with no guard replaces, as the live run did (`beats what it displaces by more than the swap margin`). The session's judge keeps the find for the review with `LoreNeed` 300 and the
  guard's line, and the lore spend still wants it. At lore 300 the pick replaces, great cantrips first. This case runs twice, lit and able to light.
- Short of a level (100 against her 82), the find is refused outright.
- At ItemDifficulty 250 the find replaces as before. This case is a control.

**`FightScenarioTests.GearLore`** runs on the re-wield rig's scripted ACE:

- A replace whose new piece ACE wields dark, where the old piece was lit, is undone. The new piece comes off and the old one goes on and lights again. Each line is checked, each piece has one wield and one take-off,
  and no error is logged.
- When the old piece was dark too, nothing is undone. This case is a control.
- The loot step's Wearing stage judges the find with the trip's published pick. Nothing comes off, and the find is kept for the review (`LoreNeed` 900).

**`WornManaWatchCauseTests`:**

- The lines for the Shoes and the Koujia Leggings name the activation and promise nothing.
- A piece whose activation is met keeps the line of before. This case is a control.

**Results.** The 10 new cases pass. With the three fixes switched off, 7 fail and the 3 controls pass. The three switches were the `NotYet` arm of `KeepsOn`, `UnlitRecovery`, and the watch's cause. With the guard off,
the field's Wearing stage replays run 10: `replace with 'Shoes' ...: wear pick: beats what it displaces by more than the swap margin 0.1 ... spells off`, and the swap runs.

The test classes over the changed files ran 1,084 tests: 0 failed, 0 warnings. The classes were `WearWhatWorksTests`, `WearPickTests`, `WearCantripsFirstTests`, `SelfEquipTests`, `WardrobeTests`, `GearLightTests`,
`LoreSpendTests`, `WornRestorerTests`, `ItemManaTests`, `FightScenarioTests`, `ResupplyStationTests` and the other gear classes, with `EngineRatchetTests` and `NoQuotedSpeechTests`.

## 147. The corpse closes after its pick-up lands; a great cantrip is never left for room (M6 sprint; `m6-loot-close-after-pickup`, `m6-cantrip-over-line`, `m6-cantrip-fetch`)

The owner asked on 2026-11-21 for two loot faults to be fixed. The first was seen on screen that afternoon. The numbers here come from the logs (UTC) by their lines, and from ACE's source at @95ef426d.

| Test | Fix on | Fix off |
|---|---|---|
| `FightScenarioTests.An_attack_while_a_pick_up_is_in_flight_puts_the_corpse_off_and_closes_it_only_after_the_pick_up_lands_M6_sprint` (the rig's ACE loses a pick-up whose corpse closed first, as run 12's) | pass | fail: the pick-up is lost |
| `FightScenarioTests.A_put_off_withdraws_a_pick_up_still_waiting_in_the_lane_and_closes_at_once_M6_sprint` | pass | fail with the withdraw off |
| `CorpseLooterTests.An_abandoned_loops_pick_up_still_waiting_in_the_lane_is_withdrawn_and_never_sent_M6_sprint` | pass | (the method's own test) |
| `CorpseLooterTests.The_preempts_close_waits_for_a_pick_up_from_the_open_corpse_to_be_answered_M6_sprint`, `..._is_bounded_by_the_drain_seconds_M6_sprint` | pass | fail |
| `CorpseLooterTests.The_pick_up_gate_names_only_an_unanswered_pick_up_of_an_item_the_open_container_shows_M6_sprint` | pass | pass (the read itself) |
| `FcaRecallBusyTests.The_recall_waits_while_a_corpse_pickups_chain_holds_then_casts_once_and_arrives` (changed: it expected the close inside the pick-up) | pass | fail |
| `DeathHandlerTests.M6_sprint_an_abort_with_a_pick_up_in_flight_closes_the_corpse_only_after_its_0022_lands` (2 grounds) | pass | fail |
| `CantripRoomTests.When_what_she_may_not_drop_passes_the_line_with_the_piece_it_is_taken_over_the_line_with_no_drop_M6_sprint` (07:36's and 07:49's numbers, with that run's top 150% and unbuffed capacity 15,750: (c) sets 144%; the sell loot's split into items is the test's, its count, burden and value the lines'; a piece that would pass 31,320 is left) | pass | fail (2) |
| `CantripRoomTests.Where_a_drop_can_meet_the_line_room_is_made_as_before_and_the_body_s_limit_and_the_slots_still_leave_a_piece_M6_sprint` (which of (a) to (c) sets the limit; never 200%) | pass | fail |
| `FightScenarioTests.A_great_cantrip_whose_take_would_cross_the_over_line_limit_is_left_and_remembered_then_fetched_under_it_M6_sprint` | pass | fail under the earlier 3 x limit: the piece is taken at once |
| `FightScenarioTests.When_what_she_may_not_drop_passes_the_line_the_piece_is_taken_over_it_with_no_drop_and_no_trip_M6_sprint` (replaces the test that pinned the old NO ROOM) | pass | fail |
| `FightScenarioTests.A_great_cantrip_left_for_room_is_remembered_and_fetched_once_a_drop_makes_room_M6_sprint` (a jump ground, no cap read) | pass | fail with the fetch off |
| `FightScenarioTests.A_corpse_remembered_at_a_fights_end_is_taken_over_by_the_next_fight_and_fetched_there_M6_sprint` | pass | fail with the fetch off |
| `FightScenarioTests.A_drop_refused_outright_ends_the_drops_the_piece_is_left_loudly_with_the_trip_due_and_the_remembered_corpse_is_fetched_over_the_line` (changed) | pass | fail with either off |

Switched off together, the three close fixes (the put-off, the preempt, the death handler) failed 6 of the 36 tests the filter ran. The over-the-line take, switched off, failed 5 of 37. The fetch, switched off, failed 3 of 37. With the limit put back to the earlier 3 x the capacity, 5 of 43 failed, among them the crossing test.

### 147.3 The open behind the action in hand (M6 sprint)

The numbers come from Qwinnie's fresh sprint log (`cache/m6/sprint/run-fresh-m6r5/one-window.log`), up to level 40 at 13:43:06.587 UTC (line 260507), and from ACE at @95ef426d.

- 379 opens were answered busy (`action #N OpenContainer ... [reason=Busy]`; the first at line 17452, 05:34:07.237). Every one was sent 54 to 100 ms after the last pick-up's 0022, one refusal a corpse, and each corpse opened at the first resend. The fight-end lines (23 to level 40) sum `loot_busy_waits=` to 379.
- The resend went 1.002 to 1.020 s after the refusal, 1.069 to 1.117 s (median 1.084 s) after the 0022. Over the whole run, all 488 opens sent between 1.0 and 1.1 s after a 0022 were taken, and all 521 sent within 0.3 s of one were refused.
- ACE's busy after a pick-up is `EnqueuePickupDone`'s one reach: 0.733 s for the human table's `Pickup` (`CastGesturePlanner.AceAnimationLength` over 0x09000001 in NonCombat; the five reaches 0.733, 0.733, 0.667, 0.667, 0.667 s). So the resend came 0.35 s (median 0.351 s) after ACE had freed her. A queued open at 0.733 s plus the 0.1 s margin saves about 0.25 s a corpse, 95 s in all before level 40, not the 379 s the timer's count suggests.
- The next pick-up was never refused: it waits in the Inventory lane, which frees it 1.46 to 1.48 s after the last 0022 (capture C2's 1.35 s pickup motion, the margin and the return stance). ACE frees her at 0.733 s and would even queue a pick-up sent during the return (`NextPickup`, Player_Inventory.cs:806-816). 377 pick-ups before level 40 followed another in the same corpse (895 corpses, 1,270 items, `loot: done looted=` lines). The lane's hold is left as it is; see the report of this change.
- The corpse walks (`loot_walk_s=` summed to 1,062.7 s before level 40) are ACE's MoveTo. The corpse weenie's UseRadius is 2 (SELECT `weenie_properties_float` object 21, type 54), less 0.2 m in Magic mode (Player_Move.cs:56-63), and any corpse within it already opens with only a turn.

| Test | Queue on | Queue off |
|---|---|---|
| `FightScenarioTests.The_next_corpse_open_waits_behind_the_last_pick_up_and_is_sent_once_when_ACE_would_take_it` | pass | fail: opened A, B, B |
| `FightScenarioTests.With_the_queue_off_the_open_goes_into_the_busy_answer_and_is_sent_again_a_second_later` | (off by its own option) | pass |
| `FightScenarioTests.A_busy_answer_met_all_the_same_is_sent_again_once_and_a_second_leaves_the_corpse_by_name` | pass | (the queue's rule) |
| `FightScenarioTests.An_open_still_held_behind_an_action_at_its_bound_is_sent_anyway_by_name` | pass | (the queue's rule) |
| `UseBusyReasonTests.A_pick_ups_chain_keeps_a_use_waiting_only_until_ACEs_EnqueuePickupDone_ends_it` (the dats) | pass | (the read itself) |
| `UseBusyReasonTests.Without_her_motion_table_a_use_waits_out_the_lanes_whole_hold_and_says_so_once` | pass | (the read itself) |
| The three `FightScenarioTests.LootBusy` cases (changed: they set the queue off and prove the five resends) | pass | pass |

## 148. The villa's errands: the Agent found by his class, the stones that are held, the peace check (M6 sprint; `m6-villa-agent-class`, `m6-villa-held-stone`, `m6-peace-asked-again`, `m6-villa-real-failures`, `m6-villa-run-memory`)

Three faults kept the villa at `writs:0/7` in runs 8 to 11 (`cache/m6/sprint/run{8,9,10,11}/step3-levelup.log`; the review in
`cache/m6/sprint/fault-review/open-faults.md` item A6). Each fix below is check before, act, check after, with a named line.

| Test | Fix on | Fix off |
|---|---|---|
| `WritHandInStationTests`: the Agent as sent (0x800095FF) is met by his class, the sign (12304) beside him is not, and both stones go to him for one writ | pass | fail (`agent-unreached`) |
| `WritHandInStationTests`: out of view, the walk goes to his point with him as its person, and the person's lookup finds him | pass | fail |
| `WritHandInStationTests`: only the Agent is `Generated` (the houses' links and the Merchant are not) | pass | fail |
| `VillaFactsSqlTests.A_placed_thing_is_generated_exactly_when_a_generator_links_it` (the pinned world SQL) | pass | fail |
| `QuestStationHeldStoneTests`: a stone fetch with one held walks, picks one more up (1 -> 2) and its done check holds | pass | fail (`done:not-seen`) |
| `QuestStationHeldStoneTests`: the four stone files are each done by the stone they pick up | pass | pass (a fact of the files) |
| `QuestPeaceAgainTests`: the guard's 1 -> 8 between the peace's answer and its check: asked again, peace, no CHECK FAILED | pass | fail |
| `QuestPeaceAgainTests`: no one else changed the mode: one ask | pass | pass |
| `VillaClimbTests`: the hand-in's failure is in the hand-over and the re-seat; the next run weighs it `failed-this-run` and never runs it | pass | fail (run twice, as run 10) |
| `VillaClimbTests`: a fetch with `done=yes` and a false verdict counts, both caves are fetched, nothing is left for the run | pass | fail |

`AtlanWandReadyTests.A_stone_held_skips_the_walk_to_it` now uses the wand file's own done item (the wand). The stone is an input there, so
the walk is still skipped. Each fix was switched off by hand, one at a time, and its tests run. With every fix on, the classes that cover
the changed files (the quest, Academy, villa, lockpick, ladder errand, restart, move-on and seat classes) passed with `EngineRatchetTests`
and `NoQuotedSpeechTests`: 881 tests, 0 failed, 0 warnings.

## 149. The trip makes what the next rung needs, and an arrival calls no trip (M6 sprint; `m6-trip-next-rung`, `m6-trip-owes-home`, `m6-trip-before-way-out`, `m6-trip-check-after-bot`, `m6-burned-75-min`, `m6-fee-own-book`, `m6-drop-refused`)

**Tests.** Each fails with its fix switched off: the fix tests named below were run against the HEAD sources of the changed files, and all
failed; with the fixes on they pass.

- `LogisticsStationTests.NextRung.cs`, over the trip rig:
  - the Redoubt's trip with the Burrow as the next rung leaves the Burrow's counters clear (its taper line over the Redoubt's keep), makes no
    way back, and says `next_rung=tusker-burrow`;
  - a rung that stays goes back and says `next_rung=none`;
  - an errand from home after the trip makes no way back;
  - the check after the visit is logged after the bot's stop.
- `AutopilotWayOutTests.M6_sprint_a_trip_the_counters_call_at_home_is_made_before_the_way_out`: a retreat brings her home, a line falls under
  its trip line there, and the logistics station comes before the next fight.
- `PackBudgetTests`:
  - run 9's Pyreal Scarab shape stands at its need 63 (60 with the rule off) and the taper at its keep (823 with the rule off);
  - the existing `AtNeeds` test now keeps the burned taper at its need.
- `BuffBotFeeTests.M6_sprint_under_the_fee_level_her_own_level_VII_spells_still_buy_the_Platinum_Scarab`: needed at level 53 with a level VII
  formula in her book, `under-fee` without one.
- For the drop:
  - `SaleVerdictTests`: the oil's row, `attuned-no-drop` on the tinkering tool, and a value-0 junk item for `value-zero-drop`;
  - `PackRuleBookTests`: the live pack's oil is kept;
  - `ResupplyStationTests.PackRules`: the oil is kept, and the appraised junk and Ust are dropped.

  The junk fixtures of the full-pack, mixed-pack and kept-burden tests are appraised first, as the drop step now asks.
- `TripLoopGuardTests` reads the trigger's shared hold.

## 150. Her own bolts: the hit wait, the attribution, the shot check and the cast wait (M6 sprint; `m6-bolt-struck`, `m6-own-bolt-aim`, `m6-shot-no-setup`, `m6-cast-wait`)

The owner asked on 2026-11-21 for the cast-reading faults of the sprint's runs to be fixed. The fault review (`cache/m6/sprint/fault-review/run*-faults.md`, `open-faults.md` item A12) named five. Each number
below was read again from the runs' logs (`cache/m6/sprint/run{5,6,9,10,11}/`: run 6's `one-window.log`, the others' `step3-levelup.log`; UTC), with its method.

**What the wrong reads did.** These counts come from the lines after each `miss: the cast was not confirmed: ServerError: ... not taken for ours`, in runs 5, 6, 9 and 11:

- **Misses.** Every one was a miss in the verdict's `misses=`: 14, 86, 81 and 8. Of those, 5, 44, 41 and 5 came second or later in a run of misses.
- **Wasted casts.** A wrong read was a wasted cast (the shot ledger's count) when no damage line had come since the send: 8, 34, 28 and 3.
- **Shot drops.** Those wasted casts made 7 shot drops of 120 s (`wasted cast 2 of 2 ... not taken for ours`: 1, 5, 1 and 0). Run 6 at 23:28:20.460 dropped a Male Tusker.
- **Walks.** They led to 7 tour walks in run 6 and 3 in run 9 ("misses in a row").

No kill was lost: the tally counts the kill lines on its own. In run 11 at 15:07:08.752 `kill 21` was logged with its loot and respawn lines, though the cast ended no-effect a second later. The recast that followed
was the one a hit would have brought.

Replayed over the action log's answers in order, the rule would have fired 20, 54, 27 and 13 times in runs 5, 6, 9 and 11, against the 5.0 s rule's 8, 62, 191 and 62. The replay ignores whether an attacker was
on her; the watch counts only then. Run 5's rise is its short spells: their waits of 3 to 5 s are now named, as the stalls they are for a 2 s cast.

| Test | The fix | Fix off | Fix on |
|---|---|---|---|
| `FightScenarioTests.A_bolt_struck_at_entry_whose_resist_came_first_is_a_resist_at_once_not_a_ten_second_wait_M6_sprint` | 150.1 | fails | passes |
| `FightScenarioTests.Under_attack_struck_bolts_leave_no_eight_second_idle_M6_sprint` | 150.1, 150.5 | fails (the idle line) | passes |
| `FightScenarioTests.A_bolt_struck_at_entry_with_no_line_is_a_miss_at_the_margin_not_at_the_cap_M6_sprint` | 150.1 | fails (3 s, no miss) | passes |
| `FightScenarioTests.A_resist_before_a_bolt_that_still_flies_is_not_taken_for_it_M6_sprint` | 150.1's bound (M6 7 AA kept) | passes | passes |
| `OwnBoltAimTests`, 6 tests (listed below) | 150.2 | 6 fail | 6 pass |
| `OwnBoltAimTests.An_untargeted_cast_keeps_the_heading_test_M6_sprint` | 150.2's bound | passes | passes |
| `SpellProjectileWeenieTests`, 7 rows and 2 facts (listed below) | 150.3 | 8 fail | 9 pass |
| `ShotCheckWeenieDatTests`, 4 rows on the dats: the shot check answers for 2128, 84, 83 and 82 | 150.3 | 4 fail ("m6-shot-no-setup") | 4 pass |
| `FightScenarioTests.A_spell_whose_casts_take_longer_than_the_seed_is_named_once_then_judged_by_its_own_answers_M6_sprint` | 150.4 | fails (12 lines) | passes |
| `FightScenarioTests.A_cast_waiting_far_past_its_spells_longest_answer_is_still_named_M6_sprint` | 150.4 | fails (4.5 s is under 5.0) | passes |
| `FightScenarioTests.The_measure_takes_the_longest_answer_once_its_sample_is_in_and_the_seed_before_M6_sprint` | 150.4's measure | passes | passes |

The six `OwnBoltAimTests` cover: the point-blank spawn past the target; run 11's live numbers; a creature's bolt at her with her target beyond her; a bolt off the aim; a bolt made on its target; and the rig's cast,
confirmed by a bolt flying back through its target. `SpellProjectileWeenieTests` reads spells 82, 83, 84, 2128, 1801, 146 and 2136 by their weenies (7 rows), checks that the showcase rows agree, and checks
that a drain and a heal launch nothing (2 facts); the drain and heal fact passes both ways.

"Fix off" means the old sources of `MagicTrackers.cs`, `ShotCheck.cs`, `FightScenario.cs`, `FightScenario.InFlight.cs` and `FightScenario.LootCut.cs`, and the extract's old JSON. The new files were kept so the
tests build. With the fixes on, the client's fight, autopilot, journey, casting, vitals and stand-in tests (6,344) pass but one: `HubFirstPlanDatTests`' Facility Hub worker, section 129's known
timing test, which passes alone. The attribution, visuals, spell host, ratchet and repository tests pass too. The rig's ACE is a script: the order of the line, the create and the VectorUpdate is run 10's, written by hand.

## 151. Portal answers, the long walk off the map, and the race lost (M6 sprint; `m6-hop-iteleported`, `m6-hop-moved-before-use`, `m6-long-walk-horizon`, `m6-race-lost-route`, `m6-hop-own-portal-named`)

The owner asked on 2026-11-21 for the travel faults of the sprint's runs 5 to 10 to be fixed. A read-only reading of `cache/m6/sprint/run{5,6,7,8,10}/` found five, each below with its log times, its cause and its rule.

**The finding.** Run 10: the three odd attempts by the same route, `by-facility-hub-barracks`, lost their race to Reapers (`the race is lost at health 149/245 ... 'Reaper' 11.9/s ... 21 alive` at 09:02:21.547; the leaves at 09:02:21.559, 09:14:23 and 09:24:50). The reader's measure: 1,654 s and 0 kills. Each leave recalled her home, and the next attempt planned the same route. The route fallback's memory (section 96, `JourneyFacts.FailedRoutesOf`) was fed only by a failed hop.

## 152. A press before a retreat for mana, and the stance after a read (M6 sprint; `m6-press-before-retreat`, `m6-press-reach-top`, `m6-stance-every-cast`)

The owner asked on 2026-11-21 for two faults of the sprint's runs to be fixed (`cache/m6/sprint/fault-review/open-faults.md`, A11 and C). Every number below was read again from the log named (UTC).

| Test | What it shows | With its fix off |
|---|---|---|
| `PressBeforeRetreatTests` (three facts, one a theory of three) | On the three retreats' numbers the old test admitted none of II to VI, and the worst try of each keeps the recall; a fizzle that would take it is not admitted (78 on the line 84); 2 fizzles are paid at 86 | the functions are new: it does not compile |
| `FightPressBeforeRetreatTests`, run 8 replayed | 135 and 125: the bolt; at 86 with 266 of 275 (her 336 of 348): Stamina to Mana Self III, 86 -> 231, then the bolts go on, and the decide never says retreat | fails: no press is to be had, and she leaves |
| `FightPressBeforeRetreatTests`, fizzles | two fizzles, 86 -> 81 -> 76, the dance ends, she leaves with the recall paid | fails: the dance pressed on to 71, under the 74 |
| `FightPressBeforeRetreatTests`, the stance | a press refused for the stance asks it, and the press goes after it | fails: the dance was set aside and she left at 86 |
| `FightStanceRefreshTests` | run 6's shape: peace, Spirit Drinker at 28 s; the stance first, then the recast, no lapse | fails with run 6's ERROR: `Spirit Drinker EXPIRED under fire: the last recast try, 28 s ago, ended: the cycle did not start: the player is not in the magic combat mode` |
| `ArmourRecastUpkeepTests`, the first | the press reaches the target one under her maximum (above) | fails: the bolt and the wait |

The rig's numbers that differ from hers are named in `FightPressBeforeRetreatTests`' summary (her maximum is the scripted mage's 426 and 275; the plan cap of III caps the dance at II and III). The 90 test classes that
cover the changed files, `EngineRatchetTests` and `NoQuotedSpeechTests` among them, 1,523 tests, pass; warnings are errors.

## 153. The respawn schedule by ACE's rule, the carrier's walk, and the run's clocks (M6 sprint; `m6-respawn-ace-rule`, `m6-respawn-kill-race`, `m6-respawn-create-cell`, `m6-respawn-reload`, `m6-carrier-walk`, `m6-ladder-clocks`)

Three faults of the hunting tour from sprint runs 5 to 11, read-only (`cache/m6/sprint/run{5,6,9,10,11}/`, the fault review's items A7, A8 and A12 in
`cache/m6/sprint/fault-review/open-faults.md`). Every count below was taken again from the logs for this section.

**The finding.** The schedule guessed in three places.

1. **A slot whose create was not seen.** It was taken as standing 60 s past its due time, a grace of Lifestone's own, with a WARN
   (`TODO(ground-respawn-unseen)`). The lines per run: 181 (run 5), 1,226 (run 6), 34 (run 7), 52 (run 8), 566 (run 9), 42 (run 10) and 78
   (run 11; the review's 75 counted to 18:18). In run 11, 37 of the 78 came in the first seconds back from a trip: 13 at 15:46:26, 10 at 16:43:57
   and 14 at 17:43:40 UTC.
2. **A kill that paired with no slot** (`respawn: a kill of wcid ... pairs with no standing slot`): 74, 298, 11, 14, 194, 21 and 66 in runs 5 to 11.
   Most were one race. The look took a slot as "seen empty" in the frame its own creature died, released the slot's memory of it, and the kill
   notice a few milliseconds later found no slot. Run 11 at 14:49:34.194: kill 7, of 0x80003FFC. At .199, slot 44 (0x5A4801C2) was seen empty ("in
   view 73.9 s, no living creature of its own"), and the kill paired with nothing. A seen-empty line within 50 ms before the unpaired kill: 56 of
   66 in run 11, 152 of 194 in run 9, 226 of 298 in run 6, 56 of 74 in run 5, and 21 of 21 in run 10. Of run 11's other 10, 5 came within two minutes
   of a return from a trip (15:47:01, 15:48:01, 16:45:11, 17:44:13, 17:44:49).
3. **What the seed could pair.** The seed at a fight's start offered each creature at the cell it stood in. After a buff pass in the ground they had
   chased her, so run 11's seeds read "7 of a slot's wcid, 0 standing in a slot's cell" (14:50:54 and 14:55:12) and "23 ..., 0 ..." (15:02:31).
   The line also counted creatures it remembered already as "left to the cell fallback".

**The finding.** Run 11 (the Tusker Barracks, 2026-11-21): 105 walks with purpose `presumed` to the Guard Tusk carrier's slot 0x5A48011D,
14:48:17 to 18:24:33, 619.3 s walked. None arrived; every leg was cancelled. Five more went to a living carrier (`seen`, 18.4 s). The carrier
preference stood all run ("tour: the carriers of Tusker Guard Tusk first" 10 times, "no wanted item is left" never), and the fight's 196 walks were
the carrier's 110, 79 timed returns and 7 loot walks.

What ended each carrier walk (the next `[fight]` line after its cancel):

| End | Walks |
|---|---|
| a target in reach with a clear line (`sight: the walk is dropped`) | 66 |
| a buff line under its hard floor (`buff refresh: the walk is dropped`), before c1144cf4 | 37 |
| the stance hold | 4 |
| self-defence | 3 |

Each cut walk was begun again from where she stood, nearer each time: one run went 167, 159, 107, 103, 89, 79, 79, 79, 70, 70, 70, 66, 66, 66, 62 m
from 15:24:41. But the order in `GroundTour.Choose` put the timed return first. Of the 35 runs of carrier walks, 29 ended in a timed return's walk
to the arrival's storey (z 0) and 6 in a change of state; the next run began again from 117 to 221 m. The carriers' five slots are on z -12, the
far end. The audit's rule for the carrier was "before anything else while the tusk is not held" (`cache/m6/sprint/leveling-audit.md` 5.1,
`m6-audit-tusk-carriers`), and the code's own comment said "before any other target or slot".

**The tests** (`GroundTourCarrierTests`, over the two-storey ground, the low storey's Guards standing for the carriers):

- `The_wanted_carrier_comes_before_the_timed_return_and_a_return_under_way_gives_way`: from L(3) at 600 s, the return to T(1) was due. The carrier's
  L(1) is offered with no return counted, and a return already begun gives way;
- `A_carrier_walk_that_begins_nearer_each_time_goes_on_and_one_that_stops_getting_nearer_is_dropped_by_name`: six walks from 80 m down to 30 m go on.
  From one cell, the seventh ask drops the errand, the carriers rest 120 s, and then a new errand begins.

**The walks saved in run 11.** With the carrier first, none of the 29 timed returns begins while the tusk is wanted: 79 walks and 409.5 s, and the 29
restarts of the carrier errand from the arrival's storey. The fix to the schedule alone saves 3 of those returns (4 walks, 27.9 s; the replay
above). How many walks the carrier then takes to arrive is not known from the log: it depends on the fights on the way.

## 170. The real buff bot and its bank, R0 and R1 (M6 item 17; D141-D144; m6-plan.md section 3.3)

**Tests.** `BuffBotBankWireTests` and `BotBankTests`, plus the accounts' `TestAccountsTests` and `AutomatedAccountRuleTests`.

**Next: R2, the creation and the kit.** The experience each skill costs comes from the dat's tables, and the targets are the stand-in's numbers. Nothing of
the real bot is seen live yet (`m6-real-bot-live`).

## 173. Her side of the real bot and the bank, R5 (M6 item 17; D141, D144; m6-plan.md section 3.3)

**Before it, master's sprint fixes came in** (merge 5ac3aa2e: master through 74c2cbb8). Only the shared docs and the test floor clashed; this
branch's sections were renumbered 160 to 162.

## 175. The bank's open items closed, and the spare pieces (M6 item 17)

**Live, 2026-11-22 (the owner's go-ahead in chat for the merge, the mod's install, the backend's restart and the bot's start).**
- **Merged to master** as 3cce774f, after master came through 30af99a6 into the branch (ef4ec26a). The conflicts were only the shared docs. On the
  merge: a clean build, and the bot, quest, ratchet, repository, mod and offline loopback tests green.
- **Qwinnie's sprint 13 had already ended** by a stop request at 04:33 UTC, before the restart (its events file: `stop=request:stop-file`).
- **The backend was restarted with the new mod:** stopped at 05:00:04 UTC, `setup-server.ps1 -ModOnly` (DLL SHA-256 0007ae38...), started at
  05:00:32. The stand-in's ledger at the start held `credits=0`, so no credit of hers was stranded by the switch.
- **Koji's brain was started** at 05:03:27 UTC (`--scenario=bot-run --account=buffbot`, no time limit), from a launcher script in
  `cache/buffbot` (gitignored) that logs to `cache/buffbot/koji-run-<utc>.log` and writes its pid to `koji-run.pid`.
  - Its post was the stand-in's own, and it walked the 2.5 m onto it. The server's position report lags the walk by about a second, so the
    "back at its post" check ran once more before it settled.
  - The mod logged at 05:03:30 UTC: `the real Koji the Enchanter is online (0x5000010C): the stand-in yields (it is not placed)`. R6 is proven
    live.
- **Not seen live yet:** a tell, a round, a deposit and a give-back. Her next sprint's first bot stop is their test, and it needs her client
  started on master 3cce774f or later.

## 176. The real bot asks for tapers, and she hands him some (M6 item 17)

**Tests.** `BankBookTests` (+6: the whole ask down to the stop line, and the given count read from a stop's line).

## 190. A creature's stamina no appraisal told (M6 sprint; `m6-target-stamina-unread`; closes `f10-target-stamina`; `FightScenario.StaminaOf`)

17 test cases were added, all in `Lifestone.Client.Tests`.

`StaminaForPickTests`, 12 cases:
- `A_kind_no_appraisal_has_read_stands_at_the_bestiarys_maximum_less_her_drains`, a theory of 7 rows: the bestiary's maximum, with drains, with a drained reading and with an enchanted one;
- `The_bestiarys_Tusker_Slave_holds_the_stamina_the_server_builds_it_with_and_her_appraisals_read`: the bestiary's Tusker Slave at the 600 the server builds;
- a theory of 4 rows for `SourceLoss`: VI, I, no loss and a loss of 1.

The M6 14 theory's 5 rows stand, called with no bestiary row.

`FightTargetStaminaTests`, 5 facts over the fight rig. A Slave whose roll failed:
- is drained by the mana loop ("it holds 600 stamina, gives 60"), with no TODO;
- is the policy's fullest source ("fullest health ... stamina 600");
- is scored by the stamina floor on 600 with its source named, and no `f10-target-stamina` line.

A Slave her drains emptied by the count is passed over by name, and Revitalize Self is cast. A landed VI counts 149 taken, not 112.

The four rig facts fail on master's code: master's sources were put back beside the new tests and run, and all 4 failed. The pure cases do not compile against master.

Two existing tests changed:
- **`FightUpkeepManaTests`.** Its Quarters rig no longer knows Drain Stamina Other. The live shape it stands for had no stamina source read, and the rig's unanswered appraisals gave that only while the fault stood. With the fix, the policy's regular drain-and-press fills keep the mana over the guard's number before any upkeep window opens. Both armour lines were still recast in time, but no upkeep fill was counted.
- **`CreatureBehaviourTests`.** Its ratchet takes `.Vitals.MaxStamina` out of its "read by no one" pattern and pins its one reader, `FightScenario.ManaLoop.cs`. The pattern asks this of the slice that moves a reader onto a value.

Results: the touched classes, with `EngineRatchetTests` and `NoQuotedSpeechTests`, passed 986 of 986. `Lifestone.slnx` builds with no warning. The full suite is the lead's to run.

## 191. No drink from a corpse while the dance covers her, no potion she does not drink, and the session's first audit tops up (M6 sprint; `m6-loot-drinks-ditched`, `m6-loot-potions-unused`, `m6-session-top-up`)

13 new tests. Each fix was switched off by hand (the fight's plan given no reading, the plan's rule never matching, the top-up never reading or never tripping, the checkpoint writing no record), and 8 of the first 12 failed.
With 191.2's rule switched off (the plan's potion branch never matching), 4 of its 5 tests failed: both plan tests and both fight tests; `IsPotion`'s own test passes either way. The tests that pass with every fix off have nothing
to switch off: the checkpoint's read of a record, the record's own sums and `IsPotion`.

| Test | Fix on | Fix off |
|---|---|---|
| `MageLootDrinksDitchedTests`: a potion is a consumable of the Misc type by its description (not a food-typed consumable, not a Misc item without the flag) | pass | pass |
| `MageLootDrinksDitchedTests`: with the reading, the Mana Tincture and the Health Elixir are left (`Ditched`) and the Mana Elixir and the Stamina Brew are left (`PotionUnused`); the platter, the pyreals and both quest wants are kept | pass | fail |
| `MageLootDrinksDitchedTests`: with no reading, her drinks go by the value rules and the Mana Elixir and the Stamina Brew are still left | pass | fail (191.2 off) |
| `FightScenarioTests.DrinksDitched`: on the dance's shape (`DrinksDitchedShape`) the corpse's Mana Tincture and Mana Elixir are left and the Diamond is taken, with both rules' check before and check after lines | pass | fail |
| `FightScenarioTests.DrinksDitched`: Mana Conversion untrained: the tincture is looted (`check before: kept`), the Mana Elixir is still left | pass | fail (191.2 off) |
| `LogisticsCountersTests.TopUp`: run 7's 665 of 850: the counters call nothing; the first audit with no record tops up to 850, once a session | pass | fail |
| `LogisticsCountersTests.TopUp`: run 6's record carried: the target is 850 (859 over the keep); a light record (333) calls nothing | pass | fail |
| `LogisticsCountersTests.TopUp`: a record of another ground reads the keep; a session with its own visit reads nothing | pass | fail |
| `LogisticsCountersTests.TopUp`: a visit's use counts only for a stretch on its ground and is summed there; another ground starts it again | pass | pass |
| `AutopilotSupplyUseTests`: the checkpoint gives the record back to the same guid only, and says why otherwise | pass | pass |
| `AutopilotSupplyUseTests`: the den at 700 of 1000 with no record: the trip first (`trigger=session-top-up`), the check after 700 -> 1000, one audit | pass | fail |
| `AutopilotSupplyUseTests`: a light record (693) makes no trip and the checkpoint carries it on; a heavier one (759) makes the trip | pass | fail |
| `AutopilotSupplyUseTests`: the session's own record is what the checkpoint writes | pass | fail |

With every fix on, the Autopilot, Mage, Journey and Fighter test classes ran with `EngineRatchetTests` and `NoQuotedSpeechTests`: 6,093 tests, 6,092 passed, 0 warnings. The one failure was a frame budget, `HubFirstPlanDatTests.The_live_Town_Network_leg_works_its_rooms_out_on_a_worker_and_holds_no_frame` (the runner's first step 322.0 ms against 75 ms, beside the live run and other lanes); it passed alone on its one rerun (5 of 5), and it touches no file of this change.

## 192. The Holding's walk and the Creature master's counter (M6 sprint; `m6-holding-walk`)

The lead asked on 2026-11-22 for two walking faults to be fixed: the walk to the Tusker Holding (`cache/m6/sprint/fault-review/open-faults.md` section C; `run10-faults.md` fault 2) and the Creature Magic master's blocked walks (`run6-faults.md` fault 3, guid 0x7DA75030). Each was replayed offline on the retail dats from the run's own start points before and after the fix. All times are UTC.

| Class | Tests | What |
|---|---|---|
| `HoldingApproachDatTests` (new, Exhaustive) | 24 | the corridor replay; the two live plans; 11 starts x 2 walks |
| `CollisionStreamerCorridorTests` | +2 | a teleport ends the corridor and the trail; a step into the next landblock keeps them, and only a jump past the ring is a teleport |
| `DryreachCreatureMasterReachDatTests` (new, Exhaustive) | 5 | 3 replays from run 6's points; the room plan goes round the furniture; the walk from the drop |
| `FacilityHubWalkDatTests`, `TownNetworkWalkDatTests` | 0 | the Blackmire pins moved (192.2) |

31 tests are added; `tests/Shared/test-count-baseline.json` is the lead's.

The suites the change could touch were run on the branch at BelowNormal, under `Category!=Loopback&Tier!=Soak`: the Movement, Session.Journey and Session.Scenarios namespaces, every Fight, Villa and FetchQuest test, `EngineRatchetTests` and `NoQuotedSpeechTests`. Of 3,958 tests, 3,955 passed, 2 were skipped and 1 failed. The failure was `PathPlannerTests`' 1 km plan at 120 boxes a tile: median 63.90 ms against its 50 ms bound, a timing test of the planner this branch does not change. It passed when run alone (median 26.93 ms). The full suite is the lead's.

## 193. Turning on the run, its options one at a time (M6 sprint walking; `NavRunner.Arcs.cs`; follows section 128)

Section 128's arcs had 1 and 5 rungs and 6 wall frames there.

Added, 3 cases:
- `TurnOnTheRunDatTests.An_arc_ends_on_the_next_legs_line` (the Network's 0x0143 to 0x0126 and the Facility Hub's 0x0121 to 0x0212): every arc ends within 0.3 m of the next leg's line, one end line per arc.
- `A_door_with_a_walk_close_after_it_is_walked_not_run_through`.

Changed:
- `IndoorSteeringDatTests`' swing pattern accepts `corner=arc`.
- The bench honours the product's defaults when `LIFESTONE_WALK_BENCH_ARCS` is unset, and takes a list.

With the new defaults the walking set (3,088) ran with 3,085 passed, 2 skipped as on the base (the Redoubt's named gap, a dungeon map) and 1 failed: `HubFirstPlanDatTests`' live Town Network leg, a worker's frame time, which passed rerun alone (5 of 5). With the experiment that preceded the defaults, three tests failed once beside other agents' runs and passed rerun alone, with the options on and with them off (31 of 31):
- `OutdoorPredictiveDatTests` (a 2 ms confirmation budget);
- `HubFirstPlanDatTests`;
- `PitJumpDatTests`.

`EngineRatchetTests` and `NoQuotedSpeechTests` pass.

## 194. A gate's line comes first, a spare outlasts a burn, the formulas stock a component, and a lapse never drops her (M6 sprint, fresh climb; `m6-gate-learn-floor`, `m6-spare-burn`, `m6-component-derived`, `m6-gate-get`)

**Tests.** 12 new tests (one is a two-row theory, so 13 test cases):
- `FreshTripsTests` (9):
  - at level 10 the plan's Impenetrability and Bludgeon Bane stay at IV, tagged `burrow` with III as the fallback, and at 9 are untagged; the plan's order is the same either way (the theory);
  - `GateWant` wants nothing once a higher level is in the book;
  - the first check on the Abode at 24 hunts the Abode through the lapse;
  - a line never learned still holds her, and `HeldDown` reads a rung's ground and not a ground no rung plays;
  - `LapseOnly`, the recast rule's four kinds, the spare keep's numbers, the derived shopping line, the open shop's buy.
- `ResupplyStationTests.FreshTrips` (2): at level 10 on the Redoubt the counters call `learn:Impenetrability III` (gate `burrow`) with 2,231 pyreals, `learn:Impenetrability IV` with 12,000, and none with 1,500 (the gate's wait note); the Burrow's Red Taper stands at keep 3, and a measure of one burned in 20 minutes raises it to 2 + 4.
- `LogisticsCountersTests.SpareTopUp` (1): on the Quarters the Orange Taper, a spare held at its profile keep 2 with the counters' keep 3, is no top-up with no use carried (the Prismatic Taper alone is short, as section 191 reads it), and with 30 burned in 228.3 minutes over ten visits carried it is short to 12 (its line 2 plus 75 minutes of that use).
- Four probes on master's sources failed as the faults did: the first check `Moved` to `outskirts`, the Red Taper's keep 2, and the gate's level III never the trip's.
- Changed existing tests, each an intended rule change:
  - `LadderLineTests`: two theories' rows at 32 and 60 now expect `rung-moved:outskirts` (an ok stop). The rig's climber built on the Den with every gate shut is a gate's hold down from a rung's ground.
  - `AutopilotMoveOnLoopTests.M6_14_gate_lapse_a_gate_line_on_none_of_her_spell_bars_is_not_hers_to_recast_and_the_gate_holds_by_name` is now `M6_sprint_gate_get_a_gate_line_on_none_of_her_spell_bars_is_put_on_her_bar_and_recast_and_still_down_the_gate_holds_by_name`. The old rule tried no pass for an off-bar line; the new one puts it on her bar and recasts once. The rig's action double places nothing, so the line stays down, the check after names it, and the gate holds her on the outskirts as before; no trip is taken for a bar.
- Regressions of the first commit (ed5a0c1a), fixed in the code, with the tests unchanged:
  - `ArmourBanesTests` (5) and `BuffBootstrapPlanTests` (2): the first commit put the gate's level in the plan's place (IV became III, Creature Enchantment Mastery Self III became I) and moved the gates' needs ahead of the first scrolls' saving. The gate's level is now only the counters' and the trip's fallback when the purse pays it and not the plan's; the plan is as it was.
  - `WholeClimbGateTests.Over_the_scripted_ACE_a_lodge_run_at_home_does_not_leave_while_a_line_has_lapsed`: the way-out trip was taken for a lapse a trip cannot cure (Armor Self IV in her book and within her reach, so no trip cures it). It is now taken only for the trip's cures.

- Run 10's `failed:travel:rung-change:run:entry-front` is the Holding approach (the fault review's section C), not this path.

## 195. Every due errand in its time, and a walk only when it is worth its seconds (M6 sprint; `m6-errand-first-check`, `m6-errand-chain`, `m6-errand-at-level`, `m6-errand-band-closing`, `m6-walk-worth`, `--fight-walk-worth`)

Two faults of a fresh climb, read-only from the sprint logs (`cache/m6/sprint/fault-review/open-faults.md`, section B). All times are UTC.

**The finding.** Nen Ai's errand (`nen-ai-pet-drudge`, from 11 before 18 once) was missed once, in run 6 (`cache/m6/sprint/run6/one-window.log`). Runs 7, 8 and 10 started at levels 53 and 60 with the same character, so their `TODO(m6-ladder-errand-missed)` lines (18:28:33, 19:19:46 and 08:01:40) only name the band run 6 passed. The miss took four steps:

| Time | Level | What happened |
|---|---|---|
| 22:51:12 | 15 | The cycle's check found Lubziklan's (from 12 before 18) and Nen Ai's errands both due. It called the first only (`FirstLadder`). |
| 23:10:05 | 15 | Lubziklan's ended well (+57,609). The same cycle's check asked nothing, because the errand had set `_questTripTried`, and it took the move-on to the Lodge (`rung-moved:lodge`). |
| 23:14:11 | 15 | The new run's first check logged no `autopilot quest:` line: its rung is read after the errands are asked, and the errands' input needed a rung (`TrophyInput`). |
| 23:14 to 23:40 | 15 to 18 | One fight cycle took her to 17 (23:18:44, 23:28:21) with no check. At the way home at 23:30:37 the held Male Tusker Tusk went first (D58), and its turn-in (+208,110) took her to 18 at 23:33:54. The check at 23:40:49 found the band passed. |

The run 5 build had the same first-check gap. Its comment on `LadderErrandAtCycle` says the first check at level 6 never asked, and Worcer's errand was missed there (15:09:45).

**The tests.** `LadderErrandTests.Chain.cs` has five tests, each failing on master 30af99a6 (checked with master's source):
- the first check runs a due errand before the first fight;
- two errands due at one check run back to back in the same cycle (run 6's two bands);
- a started errand that stays callable does not hold back the next due one;
- a level-up in the fight stops the fight in a lull for an errand due at the new level;
- at a way home, the band's last level runs the errand before the held trophy.

Six tests that proved the way-home path now make the errand due once the fight runs (`DueInTheFight`), so they still prove that path. Rigs with no quest station and a level inside a catalog band now set `LadderQuests = false`, as `LadderLineTests` already did: `AutopilotBuffBotTests`, `AutopilotWayOutTests`, `WholeClimbGateTests` and one `AutopilotHostTests` case.

**What master already changes, offline.**
- Section 156: nothing. The Redoubt's profile names no hold spot (`sources.hold_spots`: none). The bench runs the hold spot's on and the tour of before, and they make the same walks, kills and seconds.
- Section 153: the tour of master already reads the respawns by ACE's rule. The bench below is that tour.

**The tests.**
- `GroundTourWalkWorthTests` (8) cover:
  - on: a walk is held against a respawn in view due sooner, and the line names both times;
  - on: a walk whose kill comes sooner goes;
  - on: with nothing dead in view, the walk goes;
  - a timed return is not begun when as many come back on her storey;
  - a timed return whose kill comes after a respawn in view is a hold;
  - report and off;
  - the option's default and values.
- `RedoubtWalkBenchDatTests` (2): the bench above, which asserts more kills and less time walking or holding in every row and less walking under `near`; and the hold spot changing nothing on the Redoubt.

## 196. Fought as they come, the lost route under report-only, and the home pass's mana (M6 sprint; `m6-as-they-come`, `m6-race-lost-route`, `m6-home-pass-mana`)

Three rulings of the owner of 2026-11-22, built on one branch (`m6/route-rules`).

**Tests** (each fails without the rule; with it switched off the three leg tests fail):

- `AsTheyComeTests` (6): the run 10 shape (3 of 11 Reapers, the 4th at 14.9 m lost, the race's numbers); the count following her heal and her kill
  rate (5, 4, 3, all 11 at a heal of 40/s); a live race already lost stands her for none; one heard on her plus two added; an unread creature ends
  the count; the race with one more.
- `RungChangeTests.AsTheyCome.cs` (3) on the run past rig, the guard's race and read given as the autopilot gives them: a chaser at 6 m that keeps
  pace and never bit is stood for, bolted and killed, and the walk is planned again; the same priced at 30/s is left to the run (no fight-back, no
  cast); three at 6, 8 and 10 m at 4.5/s each: she stands for the nearest two, and when they are dead the third alone, in the same fight-back with no
  peace between.

**Tests** (`PortalAnswerTests`): the report-only test is rewritten for the rule (one lost route of two is no exception; the second gives the
crossing up and marks it; the check after names it), and a new test shows the way out lets only the marked crossing hold, the process's mark
included.

**Tests:** `HomePassManaTests` (2, the real vitals keeper at home, mana 40 of 100): nothing due, the keeper is asked mana 0% (switched off it is
asked 60%); a line due, the 60% stands. `BuffCycleTests.M6_home_pass_mana_the_pass_reading_at_the_start_margin_reads_the_start_rule_as_the_pass_does`:
37 s after a start pass over 2,700 s lines none is due (the margin alone named 24); 400 s after, all 24 are.

13 tests added, one rewritten: `AsTheyComeTests` 6, `RungChangeTests.AsTheyCome.cs` 3, `HomePassManaTests` 2, `PortalAnswerTests` 1 new and 1
rewritten, `BuffCycleTests` 1. Run with the neighbouring classes at BelowNormal (`RungChangeTests`, the run past, the losing race, the survival
layer, `PortalAnswerTests`, the buff cycle classes, `FightBackLootTests`, `AutopilotKeeperFightTests`, the approach and ladder classes,
`EngineRatchetTests`, `NoQuotedSpeechTests`): 442 passed. The lead runs the default suite on the merged branch.

## 197. The retail oracle: the client's own collision code, called offline

**2026-11-22, the first finding.** `CSphere::find_time_of_collision` (0x00537630) and `Plane::which_side` (0x00444880) keep their sums on
the x87 stack at 53-bit precision; the ports summed in single precision through `System.Numerics`. `sphere-toc` differed on 48,476 of
100,000 samples, by about one part in ten million; `which-side` on 6,685 of 100,000 (points a hair off a plane read as on it at epsilon 0).
Both ports then summed in double precision in the client's order and agreed on 200,000 new samples each.

**2026-11-22, the primitives that take plain structures (the sweep's first stage).** 24 more verbs and `sweep`. On the first sweep (20,000
samples each, seed 11) 11 functions matched and 15 differed, from 2 samples (`hits_sphere`) to 7,736 (`sphere_intersects_ray`), all on
single-precision sums. One more was a behaviour: `CSphere::intersects` (0x005351E0) counts spheres within `F_EPSILON` of touching as
intersecting (ACE deviation 31; deviation 32 is the precision). The machine code settled two readings the decompile lost
(`adjust_sphere_to_poly`'s contact sign, closing `docs/physics.md` §4's TODO; both sphere tests' edge distance). After the fixes all 26 matched
on 200,000 samples each (seed 7). `RetailOracleCasesTests` pins eight answers the old port gave differently; `SphereTests.Sphere_Intersection`
expects a touching pair to intersect. The W7 comparison with ACE (`cache/world-walk/sw-moves`, `sw-ace`) still ended all 9,861 steps within its
5 cm tolerance. Commit 7c5cfa40.

**2026-11-22, the moves on a transition (the second stage).** The oracle built the client's `OBJECTINFO`, `SPHEREPATH` and `COLLISIONINFO`
in its own memory (offsets from the constructors, `init`, the setters and the moves' reads) and gave Lifestone's `Transition` the same state.
17 new verbs: 9 matched at once, 8 differed on 1.4 % to 28 % of samples, all last-bit centres, offsets, normals and walk interpolations. After
the fixes all 43 matched on 200,000 samples each (seed 29); `RetailOracleCasesTests` pins `adjust_sphere_to_plane` on an upright wall. Commits
c04b4f0f, 1d3eca4e.

**2026-11-22, the client's world, the BSP trees and whole steps (the third stage).** The oracle answered the client's data requests with its
own unpackers (d0594729: all 1,258 models with physics unpacked as Lifestone decodes them; the six BSP node queries the same), then ran the
client's whole start-up initialiser tables and built its own landscape (1a0700d4). The `steps` verb ran the world walk's moves through both:
36 of the first 86 matched, then 82 once `AcFrame` computed as the client's `Frame` (3365df0c), then 9,298 of all 9,861. A trace of both
sides (`--trace`) found what was left: the oracle's world lacked environment cells' statics until it ran `CEnvCell::flush_cells` (235 doorway
differences to 18); then `adjust_offset`, the three `Frame::combine` products with `set_rotate` and `grotate`, `cliff_slide`, a building
part's renormalised frame and `BSPTREE::step_sphere_down` took the rest to 0 (3a71838f). Headings brought out the orders of
`Position::localtoglobalvec`, `Position::localtoglobal` and `Plane::localtoglobal`; walks of ten strides the rest on an object's sphere
(`CSphere::intersects_sphere`, d8a6f319): 97,770 of 97,770. `lockstep-renald` showed the client's body stops on the floor at Renald's
counter where `RenaldCounterStepDatTests` had asserted our old arithmetic's two step-ups; the test now asserts the client's end. The W7
comparison with ACE: 0 of 9,861.

**2026-11-22, the motion model (phase B).** Each body moves itself: the client's body has its own motion table, movement manager and motion
interpreter, a stub weenie that answers as `OfflinePlayerWeenie`, and PhysicsTimer's clock (8701e3b7: walking and running the same at once).
A standing turn differed in the orientation's last bit until `CSequence::apply_physics` kept its quantum unrounded (97d0a06b: six scenes).
The server's MoveToPosition, handed to the client as the bytes the server writes, then differed in three places, each fixed to the client's
arithmetic: the heading snap at the end of a turn (`Position::heading` and `Frame::set_vector_heading` normalise to floats first, and
`Frame::set_heading` multiplies by the client's pi/180, 42 starts); a walk-to-use stop 0.4 m short (the client's `_StopMotion` and
`_DoMotion` adjust the caller's own speed in place, as ACE's do, so a steering turn and the stop compound; ours adjusted a copy, 1 start);
and `Position::cylinder_distance`'s gap at 53 bits. Jumps differed in the air and at the landing: `UpdatePhysicsInternal`'s moves and new
velocity, `calc_friction`'s dot and the landing bounce in `handle_all_collisions` now round where the client stores (45, 60 and 49 starts
to 0). The full sweep then ran every scene over all 598 blocks: 1,938,612 checks of 884 starts, none different. Two harness faults were
found on the way: bodies the verbs left in the client's world met the next verb's body (each verb now takes its bodies out), and the stub
weenie's code stubs, 64 KB of address space each, filled the 32-bit process after about 540 starts (one stub weenie a scene now).

**2026-11-23, targets, long jumps and whole walks (phase B done).** The server's MoveToObject and TurnToObject need a target in both worlds: a
person stands at the scene's point, each world placing its own, and the client finds it through its object maintainer. The walk-to-use's
stick then turned her one bit off: `StickyManager::adjust_offset` takes the gap and her heading as their functions return them, unrounded.
Reading every heading the MoveTo manager subtracts, before a scene failed on it, gave the rule `docs/retail-oracle.md` now states: each
caller stores one of the two headings and takes the other unrounded, and the steering keeps its turn unrounded through its tests. The full
sweep then found one start of 884 differing three float steps in the heading to a target across a landblock's east edge:
`Position::get_offset` keeps the x sum of the block offset and the target's x unrounded and stores the y and z sums, and the port rounded
all three (one port now; `PositionFrames.Offset` was a second). Standing long jumps (`charge_jump`, confirmed at 0x00528DD0) agreed at once.
Then the whole walks: the controller reports each call it makes into the body (`PlayerMovementController.BodyCommands`), and the oracle
hands each to the client's body at the same point of the frame, so each body moves itself on Lifestone's route walker's keys. The walk
bench's 40 hub legs (42,346 frames) and the world walk's 60,788 room legs on the bench's 77 landblocks (7,542,845 frames) agreed bit for
bit, every leg walked. The full sweep then ran all 90 verbs, none different: the twenty motion scenes over all 598 blocks, 3,476,446 checks of 884 starts each. One harness fault was found on the way: the hook that answers the client's data requests kept every request of the sweep in one list, which outgrew the 32-bit address space after the room walks (the sweep now clears it before each verb).

**2026-11-23, the planner and the walker (the goal's layers 2 and 3).** The ghost of her body came first (docs/physics.md section 17): a copy
of the whole physics state, stepped in a mirror of the same world. Six ghosts, each copied again every 23 frames wherever she was, took 150 s
of seeded keys beside her and were compared with her in every field after every frame, floats by their bits: 9,000 frames among Holtburg's
buildings with fourteen people round her (792 frames against a wall, 27 against a person, 1,763 in the air, 36 cell changes) and 9,000 in the
Training Academy's rooms (2,164 against a wall, 38 room changes), no difference. A copy costs 2.1 microseconds and a physics step of a ghost
72 (Debug).

The pilot was then built on the walk bench, a trace at a time (docs/wayfinding.md, "The ghost pilot"). What the traces showed, in the order
they were met:

- The rigs hand a step's key presses to the controller at the frame's end, so the body copied in that step holds the keys of the frame
  before: the plan's first ghost is given the keys the runner has sent.
- At 60 frames a second two frames are 1/30 s to the last bit (`PhysicsGlobals.MinQuantum` is `1.0 / 30.0`), so the gate runs after two
  frames or three by the clock's rounding. A ghost ticked by a measured frame (a difference of two times) stepped on other frames than the
  rig. The rigs now give the runner their exact frame; a real clock needs the steady step.
- A turn judged by the straight line after it took lines that met a wall further on. Every leading candidate is now run on the ghost.
- A tour's next leg begins while she still coasts from the last: a plan that begins with the keys up, or facing away from its line, stops,
  turns in place and then runs.
- A ramp that turns back under itself (Tusker Cave) has two legs at one place seen from above: the line carries heights, and its ramp
  ends are kept.
- The runner's replan at 3 m off the route fired on turns the ghost had already run clean: a plan's frames are exempt from it.
- A turn whose end left no room to stop was kept, and the stop then touched the wall: a turn is kept only if a stop from its end, run on
  the ghost as the keys would really go up (one step after the turn key), meets nothing.
- At arrival the runner lets the run key go, and that changes her coast (the glide of docs/wayfinding.md, "Found and left for the next
  step"): the run key is part of the plan, and the coast after arrival is run on the ghost with it up.
- Each of these moved which leg was affected, because the legs of a tour chain. So the rule was made structural: a route is piloted only
  when its whole plan reached the goal and no step of it, nor the coast after arrival, met anything; any other route is left as it was.

The walk bench before (the predictive steering, 9202e5ab) and after, leg by leg: the 40 hub legs went from 38 wall touches, 1,560 keys and
170 stops mid-walk in 680.0 s to none, 860 and 9 in 571.8 s; the 997 dungeon legs from 114 wall touches, 17,676 keys and 1,314 stops in
5,207.0 s to 16 (13 on the nine jump legs, 3 on legs the ghost did not walk), 11,672 and 166 in 4,871.5 s, with the same 4 legs that have
no route, no rung, and 9 replans, each a jump's own. The body was where the plan put it after every one of 126,496 physics steps. The hop
sets have no leg worse (24 wall touches to 8; with the seek 2 rungs and a replan to none). The world walk's rooms went from 60,671 clean
legs of 60,788 to 60,719: 48 fixed, none newly bad. One dungeon leg is worse (tusker-barracks/0148, a touch): the other steerings' walk
from where the piloted leg before it ended.

The steady step and the plan on the thinking thread are proved offline only (`GhostPilotDatTests`: on frames of 12 to 22 ms the body is on
its plan at every step with the steady step, and off it four times without). Not run live: the server's position echoes constrain her
(`ConstrainTo`, docs/physics.md section 12, D23) and so may move her off a plan; how often is not known, and each such step shows as a
difference in the log (`the pilot plans again`).

**2026-11-23, the arrival.** The first pilot let the runner end a leg as before, as she entered the arrival radius, and the bench's
tours hid what that cost: the next leg began while she still moved. Leg by leg against the predictive steering, 75 dungeon legs on the same
route were more than half a second slower, and their traces showed one pattern (tusker-retreat/01EA, tusker-temple-20-40/0105,
tusker-quarters/0127, holtburg-redoubt/01A3): she took the last corner at a run, passed the spot outside its radius, stopped, turned
right round and came back, up to three turns in place. The causes, each read from a trace:

- A turn was judged by how far along the line its run got, and a run to the line's end that missed the goal got as far as one that
  reached it.
- Every heading that ran in at the goal was refused: the coast after the runner's arrival met the wall beyond it. That coast is the glide
  (the run key goes up with forward as the runner lets every key go), 2.5 m against 0.8 m.
- With the plan ending at rest instead, a run of one physics step from rest and its coast carried her 1.32 m, from 0.64 m one side of
  the spot to 0.68 m the other (tusker-retreat/01EA), and the plan hopped across the spot until it gave up.

So the plan now ends with her standing on the spot (docs/wayfinding.md, "The arrival"): the coast is planned with the run key held and
the runner ends the run after the plan's last step; a run that misses the goal is worth less than one that stops short; she never runs
past the spot; and the last steps are walked where no coast from the run rests inside the radius. Two changes tried with these made the
bench worse and were taken out: a turn accepted for reaching the goal with no run after it (4,898.6 s and 139 stops over the dungeon
tours against 4,839.5 s and 102), and a turn taken for 0.15 m nearer the spot on a run that already arrives (4,845.0 s, 125 stops). A third, setting off at a walk where no
run from rest gets 2 m, changed no leg of the bench nor the rooms leg it was built for (0x0015, 01CC to 01C8, whose first step meets
something at a run and at a walk alike), and was taken out too.

The bench after (label `after` against `base`): the dungeon tours in 4,839.5 s with 102 stops and 11,042 keys (4,871.5 s, 166 and 11,672
before the arrival; 5,207.0 s, 1,314 and 17,676 with the predictive steering), 13 wall touches, all on the nine jump legs; every other
leg that has a route is piloted to its end (16 were left to the other steerings before). The hubs take 585.1 s (571.8 s before: each leg
now includes its stop). The rooms have 60,717 clean legs of 60,788: 49 fixed against the baseline and 3 newly not clean, one leg in
three copies of a landblock that the pilot leaves to the other steerings, whose walk there differs from the baseline's from its second
frame. `GhostPilotDatTests` measure the rest: 0.04 m from the spot under the steady step, 0.47 m before.

**2026-11-23, the live look.** Qwinnie (level 74, Run 15 and 60 with her buffs: `tools\fight-sim.ps1 her`) ran 30 minutes on master
42412c54e: the scarab trip to Uziz, the buff pass, town trips and the kill task's errand, 56 walks, 5.8 km, no fight. 54 walks arrived and two
had no route (the portal's keep-off). The pilot confirmed 20 routes and played 11 to their ends, all short; it left 45 to the other
steerings. Three faults that no rig has, each then reproduced in `GhostPilotLiveDatTests` from her logged start (the Town Network's drop to
the Facility Hub portal's room):

- **The leash** (17 routes, "no way on"). The client constrains the player to the server's last echo of her position; a ghost gets no echo,
  so it slowed after 5 m and stood still at 20 m. Every walk the pilot played was shorter than the leash. The echo is now held to a known
  step and the ghost takes it to the same one (docs/physics.md sections 12 and 17). The leash also explains three of her five differences:
  1.2 to 3.5 mm behind the plan after 20 to 85 steps of a run.
- **A long frame** (the other two differences, each at the first step of a turn in place, right after the plan came back: 2.7 degrees
  further round, one step's turn). A frame of two steps' time was one step of twice the length. Physics now takes one steady step and
  catches up. The control without the catch-up: 4 differences and the route left on a walk with an 80 ms frame every 40.
- **A spot against a wall** (6 routes, "no clean turn in place"): `StoppedShort` (docs/wayfinding.md).

Left as found: 10 routes that began on the run (`TODO(pilot-on-the-run)`). Outside the walking: the run's 30 minute rule never ended it
(each rung change restarts the run and its clock), and the game's own timeout stopped it at 45 minutes.

**Sprint 20's walking faults** (2026-11-24 and 25; the logs read were sprint 20's, 62 walks, and the fresh character's run, 279 walks
when read). What was reproduced offline, what was changed, what is left:

- **Routes begun on the run** (10 hand-overs in sprint 20, 92 in the fresh run when read, 90 of them on the land). A plan made on the
  thinking thread now begins with a lead and is joined at the step she has reached (docs/wayfinding.md, "The lead"). Proved in a
  dungeon's rooms: a walk stalled 0.6 s in mid-run is off its plan once, planned again on the run and piloted to its end. On the land
  it is built and off: the shop walks' bench (below) is 4 to 9 % slower piloted from each doorway.
- **No heading with a clean run** (103 hand-overs in the fresh run when read). Three causes. A pocket by a wall, reproduced on the hub
  legs (3 of 40 lost at Run 100, 4 at Run 15, with 6 and 12 wall touches) and fixed by three rules of the turn in place, with the plan
  made again by the plainer rules when the strict one does not end clean. A shut door 5 m ahead of the Facility Hub's drop (7): the
  pilot has no doors (`TODO(pilot-doors)`). Walks of 2 m to the Town Network portal in Holtburg (13), which arrive in a second either
  way. The 13 at Holtburg's lifestone arrival are not reproduced: the same start is piloted offline; the refusal now says what each
  heading met.
- **Doors** (the villa's house-portal walk: 71.6 m in 30.3 s live). Reproduced: `VillaPortalWalkDatTests` walks it in 29.1 to 37.2 s with
  0 to 2 rungs. Not changed.
- **The fight's stops at corners** (122 in the Tusker Armory in sprint 20). Reproduced on the walk bench: on the Armory's 52 tour legs
  the fight's steering stops 49 times (34 corner turns, 19.8 s standing) and the pilot not once; over all 997 dungeon legs 1,314 stops
  against 101. The fight's runner has no pilot (`TODO(pilot-fight-walks)`). Not changed: a fight is proved live.
- **A cancelled fight walk left no record** (90 started, 3 ended): `run ended Cancelled`.
- **The echo counts**: a run's own now, and a report unanswered for six holds is forgotten (`echo_steps_max=156` came from a message
  matched to a report made long before).
- **The rung outside Renald's door** (0xA9B40029): not reproduced; the shop bench's same walk with his door open has no rung at Run 60,
  150 and 230.
- **The Holtburg blacksmith skipped on every trip of the fresh run** (12 walks Blocked): not reproduced with the forge, every placed
  object of the town and both buildings' bodies; the plan's failure now logs its reason and the bodies stamped.

The walk bench against master 9c2e42c4 (Debug): the ordinary and predictive sets are unchanged. Hubs with the pilot 585.1 to 584.7 s.
Hops 272.2 to 266.0 s, wall touches 5 to 2, stops 25 to 14. Hops with the seek 297.6 to 296.0 s, wall touches 13 to 9, legs the pilot
left 7 to 2. Hops that end by a use 273.1 to 269.9 s, wall touches 7 to 6. Dungeon tours with the pilot 4,839.5 to 4,839.6 s, 13 wall
touches both, legs left 6 to 4. Legs that are worse: three hop legs to the Neydisa portal (0.8, 2.1 and 0.8 s) and the seek to Mayoi
(2.3 s), each with fewer keys and no more wall touches; the use legs to Lin and Uziz touch a wall once where they touched none, and are
1.1 and 2.5 s faster. All of them end at a spot that stands 0.45 m from a wall, where the plan stops short and the other steerings
finish. The world walk's rooms, 60,788 legs: 60,718 to 60,724 clean, six fixed (the three copies of 01CC to 01C8 the first pilot merge
lost among them) and none newly not clean. The hub legs at other Run skills on the steady step, with the pilot: at Run 15, 4 legs left
to 0 and 12 wall touches to 0 (908.7 to 908.2 s); at Run 100, 3 to 0 and 6 to 0 (581.7 to 582.6 s); Run 60 and 230 unchanged (669.2
and 470.8 s).

**The pilot at doors** (2026-11-25, branch `m6/pilot-doors`). Where a shop walk's time goes, on the shop walks' bench at Run 150 with
the doorway rules: open ground takes 0.45 s for 4 m; the first 4 m out of a shop take 3.4 to 4.2 s and the last 8 m into one 3.9 s. Two
doors cost 6.5 s of a 21 s walk. The turn out of the doorway, which the first try blamed, costs 0.4 s.

What the server does at a Use, read from ACE (`Player_Move.cs` CreateMoveToChain, `Creature_Navigation.cs` Rotate and GetRotateDelay,
`Door.cs` Open @95ef426d): inside the door's use radius it sends her a TurnToObject, waits the time it estimates for that turn (the angle
over her motion table's turn rate) and opens the door, which is Ethereal at once. The 125 door waits of the fresh run's log
(`the door opened: walking on ... waited_s=`): least 0.033 s, first quartile 0.134, median 0.533, third quartile 0.817, 95th percentile
1.0. The bench's door feed now does the same (her own turn for the TurnToObject, then 0.1 s), and the doorway rules wait 0.6 to 1.3 s on
it.

Built (docs/wayfinding.md, "The pilot at doors"): the plan to a stop in a shut door's reach, the Use from there, the plan beyond the open
door; a turn on the run back to the line from further than 1.5 m off it, on the land; a standing plan's lead of 4 steps, not 12. The shop
bench: 159.5 to 145.2 s at Run 60, 133.2 to 117.9 s at Run 150, 121.5 to 112.8 s at Run 230; stops mid-walk 7, 10 and 10 to 3, 4 and
7; wall touches 1, 2 and 3 to none. The villa's house-portal walk (`VillaPortalWalkDatTests`, six rows): 29.1 to 37.2 s with 0 to 2
stuck rungs, to 17.2 to 21.5 s with none. The walk bench's pilot sets (hubs, hops, hops with the seek, hops that end by a use, the dungeon
tours) are the same leg for leg as master 370f8b1b, with the option off and on: none of them has a door, the turn back to the line is the
land's, and their plans are made in the step, where there is no lead.

A finding on the way (`TODO(pilot-stall-finish)`): the test of a body stalled 0.6 s in mid-run passed at its three stall times and, with
the shorter lead moving the walk eight steps earlier, failed at one of them. Of 14 stall times then tried, four do not end clean. The
rows are now three of the ten that do.

Tried and dropped: joining a plan made standing at any later step when she is settled (no motion pending). Her first step of a turn in
place then differed from the plan's on every walk (the body left its plan 4 times at the start), so a standing step is not the same body
a step later, and the lead stays.

**The pilot at doors, the remainders** (2026-11-25, branch `m6/pilot-doors-2`).

- **The land carries no height.** The stops mid-walk on the land, the plans declined at Renald's counter and the stretch of
  `candidates=0` on every walk between the two shops had one cause: the pilot's distance from its line counted the line's height, the
  straight slope between two vertices, and the hill there lies more than 1.5 m off it. Found by playing the clean first part of a
  declined plan, which put the decline 30 m from the shop, on the hill, and not at the counter. The turn back to the line of the merge
  before it was a patch over this and is removed: the bench is the same to the tenth of a second without it.
- **Doors.** The reach has her body's radius; the plan's line ends exactly at the door's stop (it ended at the vertex before it when
  that was within 0.5 m, and she then rested out of reach); the door step waits for the pilot's own stop, so a door with the short reach
  is Used from inside it.
- **A spot against a wall** ends the run where the plan rests (docs/wayfinding.md): 14 hop legs better, none worse.
- **Tried and dropped,** each measured on the shop bench: a turn on the run from far off the line judged only by the run after it
  (119.5 against 117.9 s at Run 150); the same while the turn slows her drift (119.9 s); the stop where the coast rests on the line,
  before a sharp bend and at a wall past one (no trip changed by more than the scatter, and the stall test's four bad times stayed
  bad); playing the clean first part of a plan that cannot go on (128.8 s: the rest of the stretch was then the other steerings').
- **Not built:** the plan beyond a door made while she waits. It needs a plan joined later than its lead, which the turn in place
  does not allow.

The shop bench, the doorway rules against the pilot at doors now: 159.5 to 146.5 s at Run 60, 133.2 to 111.1 s at Run 150, 121.5 to
105.4 s at Run 230; stops mid-walk 7, 10 and 10 to 2, 0 and 3; no wall touched and no route left to the other steerings.

**The pilot on a raised door's stairs** (2026-11-25, branch `m6/pilot-stairs`). The land's missing height had a hole: the flight and the
covered walk of a Refuge hut are outdoor vertices too, so the line up to Brighteyes' door carried no height, and the ground beside the
flight and under the deck was on the line seen from above. Live (`cache/m6/sprint/run-fresh/one-window.log`, 23:31:40 and 23:42:45 UTC)
the plan came to rest under the deck at (178.3, 34.9, 58.0), 5.6 m below the door (`rise_m=5.595`), the door was out of reach, and the
walk climbed four rungs: 31.4 s for a 44.8 m route, and 8 of the run's 10 rungs to that hour. `BrighteyesWalkDatTests` rebuilt it with
the door in the world: at Run 150 the same rest, four rungs and 33.1 s; at Run 107 and 230 the ghost happened onto the flight. With a
vertex over the land keeping its height, the climb takes 8.5 to 10.8 s at Run 60 to 300 with no rung and no wall touched, and the way
down 8.7 to 9.2 s.

**The pilot and a goal that is a person** (2026-11-26, branch `m6/pilot-agent-hall`). The writ's walk to the Agent of the Arcanum
(`cache/m6/sprint/run-fresh-r2/step3-levelup.log`, `journey-cell-24`, 12:10:52 UTC): the pilot ran the 77 m to his hall's door in 8 s, left
the route after the door, and the other steerings took 30 s inside, with 11 stops, two rungs and a touch of the wedding planner
(`run_s=40.0 rungs=2 stops=11 door_walk_s=14.2`). Rebuilt on the shop bench with the hall's three people in the world and the walk's own
goal (him, within 1.5 m): the plan's ghost walked on to the route's end, which is the Agent, met him or the planner on the way to him,
and the plan was dropped whole (18.0 and 19.4 s at Run 150 and 107, both people touched). With the line ended in range of him the walk is
14.5 to 16.6 s at Run 107, 150 and 230, nobody touched, no stretch left to the other steerings. The live refusal read `19 left the line`
where the rebuild reads `met something at the first step`; the live cause is taken to be the same and is not proved.

On the walk bench (`h1` against `h0`, the same tree without the edit): hubs, hops and the dungeon tours the same; the 28 seeks to a
portal 289.8 to 292.2 s with 54 turns in place for 69 and 9 stops for 12; the 28 walks to Use one 266.9 to 267.1 s. The Refuge's climb is
0.1 to 0.4 s slower (she stops before Brighteyes and no longer runs into her); the villa walk 0.1 s.

**The server's walk for the last metres to a person** (2026-11-26, branch `m6/use-hand-over-people`; the owner's question). Portal hops
already hand over: 93 times in `cache/m6/sprint/run-fresh/one-window.log`, from 2.0 to 59.9 m, median 16.4 m. Tried first and dropped: a
pilot plan that ends outside a portal's touch (hops-seek 292.2 to 307.4 s with a stop, 296.2 s without; hops-use 267.1 to 270.5 and 267.4 s).
The hand-over inside the stations' 5 m use reach is built for walks to a person. On the writ's walk it changes nothing: the Agent stands
behind his hall's inner doorway, the line to him clears 1.7 to 2.4 m out, and the walk takes 14.4 to 16.5 s against 14.5 to 16.6 s. No walk
in the tests has a person in an open room, so the gain is not measured.

**The pilot for the fight's walks** (2026-11-27, branch `m6/fight-walks`). Live before it, `cache/m6/sprint/run-fresh-r3/step3-levelup.log`,
2026-11-26 22:02 to 2026-11-27 03:51 UTC, the Tusker Armory: 315 walks named `ground-walk` (304 cancelled, 11 arrived), 2,051.4 s,
8,820 m, 4.30 m/s, 441 stops (167.6 s), 830 turns in place, 31 wall touches; the journeys' 257 walks of the same log, on the pilot, ran
7.04 m/s, a plan took 92.7 ms on average, and the decisions waited for the thinking thread 326 times (median 83 ms, the longest 1.66 s).
The fight's walk now takes the same options. The bench's fight sets, the steady step on, 997 legs a set, by Run skill, without and with
the pilot (legs arrived inside 4 s / wall touches / stops):

| Run | Without | With |
|---|---|---|
| 10 | 78 / 17 / 214 | 88 / 0 / 0 |
| 50 | 206 / 27 / 313 | 200 / 2 / 7 |
| 100 | 288 / 34 / 380 | 306 / 3 / 10 |
| 165 | 356 / 45 / 501 | 376 / 3 / 27 |
| 230 | 416 / 57 / 650 | 442 / 16 / 59 |
| 315 | 432 / 80 / 890 | 460 / 16 / 90 |
| 400 | 446 / 95 / 986 | 476 / 15 / 131 |
| 600 | 408 / 108 / 1,305 | 498 / 12 / 182 |
| 800 | 274 / 225 / 2,953 | 493 / 9 / 508 |

Run 50, 165, 315 and 600 were the spot check for a finer grid: each lies between its neighbours on every count, so none was added. The
counts step in two places, the same with and without the pilot. The jumps: the tours' pit and plate jumps are no edge for a body whose
flight is too short or whose landing run is too long (Jump 100 in the bench), and the legs beyond them end `rooms-no-path` with her on
an ordinary floor cell, never in a pit: 100 legs at Run 10, 66 at Run 50 to 165, 4 to 10 at Run 230 to 600, 78 at Run 800 (the Tusker
Holding's plates: the floor past the landing is shorter than her stop at that speed). And the run rate's own step at Run 800. Found and
left: in the rigs that plan in the step, a leg begun in the step after a cancel, while she coasts, lands 5 mm off its plan at the first
step and is planned again (233 of 1,227 plans at Run 230); the game's plans are made on the thinking thread with a lead, which the
ghost coasts through. Not seen live.

## 198. Retail collision vs ACE: the 231 differences traced (world walk W7, `PhysicsCompat` rows 8-24)

**Tests:** `AceDeviationSwitchTests`:

- every switch is off in `Retail` and on in `Ace`;
- retail `validate_walkable` answers OK for a steep sunk plane, and ACE's switch answers Adjusted;
- the 0x203F diagonal point: the exact test gives the second triangle, ACE's float test the first;
- the cell array: retail empties per search, while ACE's keeps its cells and fills a removed slot first.

## 200. The wake reach on a travel leg and a quest walk (M6; D145; `--travel-aggro`)

The owner's direction of 2026-11-22, built on one branch (`m6/aggro-reach`) in two commits: the travel legs first, then the group in
pieces, the witness and the quest walks.

**What sprint 15's log already showed.** The walk-awareness shadow counts the creatures a leg passed inside their own disc and outside the
pinned one. It wrote 7 leg lines in `cache/m6/sprint/run15/step3-levelup.log`: the hop leg to pathway-to-crater-lake-front passed 26, of
which 25 were then among her attackers; three run legs to an entry front passed 11 (9 attacking), 13 (9) and 13 (11).

**A fault the pieces rig found: the spot at the reach's edge.** At its first run the far tusker's spot was the farthest point within her
bolt's reach, 71.7 m against 72.2 m. She stops up to `SpotArriveMetres` (1 m) short of a spot, so she stood 72.7 m off. The fight-back read
the bolt as out of range and ran past it (`it stands 72.7 m off (planar, as ACE measures), beyond Ilservian's Flame's range 72.2 m`), and the
pull cast nothing. The spots are now chosen within the reach less the stop's tolerance and one sample (70.7 m for 72.2 m). The same rig then
opened from 70.2 m and killed the tusker.

**A second fault: a creature left for its distance counted awake.** In the same rig, before the first fix, the far tusker the fight-back left
at 72.7 m was logged `woke: ... of her pull` while it still slept. Both hosts now count only a creature chasing her or heard attacking her.

**A third: a judgement cached for the leg.** A race read lost or a number not read was kept for the whole leg. Those two are now read again
each second; only pull and too many stand for the leg.

**Tests: 31.**

- `WakeReachTests`, 18: the disc and the masks; a bypass; the waker and its kind and friend-kind calls (an Armored Tusker calling a Tusker
  Guard and a Virindi Servant); the Tolerance cases (Silver Tusker 8544, Auroch Bull 20, Straw Drudge 2442); one hop only; a creature on her;
  the spot at her reach; the spot inside an earlier group's disc and never behind its entry; a creature that never wakes; two storey cases;
  standing inside a disc; a bent route; no route; each member an opener with its own calls; the bolt's Tolerance mask; a creature of an
  earlier group in no opener's call.
- `PullOnPurposeTests`, 5.
- `RungChangeTests.WakeReach.cs`, 6: the pull and the bypass; the reroute; report; off; the group in pieces (a reroute, then a split at the
  far edge opened from 70.2 m, then the two left pulled together, then the near edge bypassed); the witness (a tusker woken inside its disc,
  and a Kilif Zefir that woke though she never came within its 27.5 m disc, a finding).
- `QuestWakeReachTests`, 2: a pull on the quest walk and the walk going on; a reroute with no fight.

**Runs,** at BelowNormal:

- The wake classes with the quest walk's and the quest skirmish's (`WakeReachTests`, `PullOnPurposeTests`, `QuestWakeReachTests`,
  `QuestWalkFightBackTests`, `QuestSkirmishTests`): 48 passed. The rung-change rig's wake tests with the planner's: 27 passed.
- The default suite, the whole solution, after the first commit: every project passed but the client's, 15,959 passed, 6 skipped and 2
  failed (`PathPlannerTests`' one-kilometre plan and `HubFirstPlanDatTests`' Facility Hub leg, both timing tests, both passed alone).
- The default suite after the second: every project but the client's passed. The client's test host was stopped after 5,474 tests by an
  access violation inside the dat reader (`DatReaderWriter.DatDatabase.TryGetFileBytes`, called from `SpellTableHost`'s background load of the
  spell table on a pool thread), a path this work does not touch. Run again once: 15,974 tests, 15,964 passed, 6 skipped, 4 failed, all
  timing tests (`HubFirstPlanDatTests`' two "holds no frame" legs, `PathPlannerTests`' one-kilometre plan, `GameSpellPageTests`' staged
  units). Those, with the first run's (`NavTileDatTests`' Holtburg tile, `AmbientScanCadenceTests`' pool read), passed alone: 10 of 10.
- A finding for whoever owns `SpellTableHost`: the dat reader's access violation in its background load killed a test host once in two
  runs.
- After master 64b67206 was merged in (7176ffb0) and the notes folded (1f174dd4), the default suite with the test-count filter of
  docs/development.md: Net 1,133, Data 1,084, Loopback project 214, Mcp 141 and ServerMod 737 passed; the client's 15,052 passed, 1
  skipped, 1 failed (`HubFirstPlanDatTests`' Facility Hub leg, a frame-budget test). Its class run alone twice failed once each time, on
  a different leg (the Town Network leg's first runner step 81.2 ms against 75 ms); each leg alone passed (4 s, 21 s). The route this
  branch publishes at each runner step is a reference compare with no allocation (`WalkAwareness.PublishRoute`).

Not run live when it was built.

## 201. Her side of the bot's stop (M6 item 17)

2026-11-22, sprint 15 (`cache/m6/sprint/run15`, master 9035b4c4, 06:07 to about 13:08 UTC, when its window was closed): seven bank stops,
which the owner read as not right. From her log, Koji's log (`cache/buffbot/koji-run-20261122T060309Z.log`) and read-only SELECTs:

- **The heavy pieces stayed with her.** At 12:58 she carried burden 36,710 of 26,850, main pack 0 of 102 free. Her review pack held 23 great
  pieces, 12,427 burden (a SELECT of container 0x80009F8D): Tenassa Leggings 1,726, a Large Kite Shield 1,380, two Koujia Sleeves 1,109 and
  1,017, a Yoroi Cuirass 1,073, and more. Each needs a defence skill, for its magic ("its magic asks Melee Defense 260 and hers is 83") or to
  wield it (the Covenant Helm and Bracers, the two pieces the safe-load ruling of 2026-11-20 named). The bank's rule skipped a piece that can
  never light for her, so none went to Koji. The owner's ruling: such a piece is never picked up. Slice E5e5's session tests built their
  never-light keepers on a Missile Defense limit; they use another heritage's piece now.
- **The given-back pieces judged three hours late.** At 06:51 her book was empty, so she asked all 26 back from Koji's notebook; none had an
  appraisal. The stops of 07:53 and 09:01 banked nothing. A resupply first read them at 09:56, and the 10:01 stop banked 21.
- **Busy refusals waited for the next stop.** At 10:01, four of 25 gives were refused with 0x1E; they were banked at 10:17.
- **A three-word material.** "You give Koji the Enchanter Reed Shark Hide Shoes." Koji's ears allowed two words, so the Shoes 0x80007000 went
  unrecorded (his 10:01:30 `TODO(m6-bank-unknown-arrival)`). The SELECT finds them in his main pack. Still to do: they go into his notebook as
  hers at his next restart, as section 178's recovery did.
- **The Atlan wand quest.** 06:52 to 07:51: a Nubilous Golem hunt for 16 Pyreal Motes (0.04 a corpse, by the create list), ended by a retreat
  (next-hit-kills, health 96 of 256) with 5 held. 07:54 to 08:59: 15 of 16 after 191 kills in 53.4 min; the second retreat at 08:59:25 (losing
  race: 47/s incoming against a 12/s heal) and the bound of two retreats gave the quest up for the run. In both fights eight of the bot's lines
  lapsed first (07:45-07:46 and 08:48): Sprint, Jumping Mastery and six Protections. She knew all eight at VI (a SELECT of her spell book), but
  they were not lines of her profile, so the lapse rule let them go (`m6-line-lapse-uncovered`).
- **What the Golems deal.** Weenie 23082's spell book (a SELECT of `weenie_properties_spell_book`) holds nine spells, among them Lightning Bolt
  IV (2.08: 8% at each attack pick, `TryRollSpell`, Monster_Magic.cs 65-87 @95ef426d) and Shock Wave IV (2.009); its melee is Hand and Foot
  Bludgeon up to 65. A first read said bludgeon only: a search filter over the simulator's output hid the spell rows. Her live hits from the
  bolt: 18 to 29 from 07:11 to 07:45 and at 08:31 under the bot's Lightning Protection VII; then 136 at 07:51:37, and 94 at 08:59:18 and
  08:59:25, each after that line lapsed (07:46:28 and 08:48:26).
- **The simulator**, `matchup "Nubilous Golem"` with `--enchant` on her saved state of about 13:08 (level 73, health 264): Lightning Bolt IV
  on her, mean and most, was 25.2 and 46 under Armor and Bludgeon at VII; 23.1 and 31 under her own VI; 25.5 and 46 under her own Lightning
  Protection VI; 59.6 and 96 under level I. With her heals, even level I has her dying in 0.2% to 1.6% of fights with four to six on her, and
  0% with one to three: the live retreats answered bursts of two or three bolts, not a death the simulator sees.
- **Her rules' limits.** At 11:01:14 Strength's floor wanted 140 against the cap's 129 ranks, at 137% of her capacity: the owner kept the cap.
  At 13:04:42 the armory's health floor wanted 330 (the Armored Tusker's unarmoured hit 165, twice) against the cap's 237; `matchup 11540`
  gave that creature's melee a mean of 3.7 and at most 12 on her, buffed. The owner lowered the floor. Sprint 15 took two retreats and three
  travel leaves, each on real danger by its own numbers: 07:51 next-hit-kills (136 against 96 health), 08:59 losing-race (a largest hit of 94
  against 110), 09:05 (falling 18.1 a second at 127), 09:08 (a death risk at 131 against a largest hit of 83), 10:22 (falling 13.1 a second at
  164). Two readings over-reached and were changed. The 23:07 Zefir read of `LosingRaceTests`, which recalled live, now holds.
  `SubFightWatchTests`' line-arm cases used a level health and use a falling one now.
- **Her pass beside the round.** The round stood her 99 s (06:49:50.087 the word, 06:51:28.970 the 28th line). Her pass after it took 60 s
  (12:09:58.351 to 12:10:57.995) and cast only lines the bot never casts: the eight banes, three auras (2117, 2101, 3258) and Robustification
  (2083), with Meditative Trance (2345) three times. Its three "server errors" were fizzles, 0x0402 (2092 twice, 2117 once). The saving is at
  most that pass's 60 s a visit; not measured live yet.
- **The pass dropped at the trip's end.** At 06:52:00.742 the trip's end read "8 line(s) to cast ... the pass runs here". At .751 the errand that
  waited for the sale (atlan-wand) started from home with no cast; her banes lapsed from 06:52:03, and she fought Zefirs from 06:57:40 without
  them. `PassBeforeErrand` closes it; `LadderErrandTests.PassFirst` proves the order.

## 217. A ground worked out from the dungeon itself

**2026-11-27, the tapers of the live run, for the kit's taper line.** The same log (`cache/m6/sprint/run-fresh-r3/step3-levelup.log`, Qwinnie in the Tusker Armory at levels 62 to 69). Its `pack budget: measured:` lines give six stretches between town visits, 74.6, 53.7, 53.9, 54.1, 54.4 and 54.5 minutes, with 452, 359, 347, 340, 321 and 242 Prismatic Tapers used: 2,061 in 345.2 minutes, 358.2 an hour of her whole time, 1.78 a kill over the 1,157 kills. Inside the 14 fight windows (16,598 s) the chat's "The spell consumed" lines name 1,861 tapers: 403.6 an hour of fight time, 1.61 a kill. The 14 fights' end lines total 935 openers sent, 235 heals, 105 Revitalizes and 131 Stamina to Mana presses, 1.215 casts a kill beside the bolts (`AutoKit.LiveOtherCastsPerKill`). The generator's burn for the Armory on her level-68 run is a mean of 258.1 tapers an hour with bolts only, 28% under the live 358.2, and 427.6 with those other casts counted as casts of the bolt, 19% over it; its kills an hour are the ranking's 289.8 against the live 250.9. The visits fall every 54 minutes because the buff bot's hour ends them (`BuffBotRule.TripUnderSeconds`, 420 s before a line lapses); she came home holding 396 to 501 tapers each time. At 02:46Z the log's budget line reads capacity 23,550, 8,263 fixed and 5,654 of supplies with 451 tapers held: 11,211 that is no taper, so 99% of her capacity is 2,017 tapers, 60,510 pyreals at Archmage Cindrue's 30.

**2026-11-27, the ranking against the live run.** The ranking (`tools\dungeon-fit.ps1 -Her Qwinnie`, worked out 2026-11-27 03:37 UTC, `cache/dungeon-fit/runs/Qwinnie/12ecaa18340e/level-68`) gives the Tusker Armory 11,200,000 XP an hour at its best spot 0x594801A3: 14 Armored Tusker slots, 29% busy, largest pack 4. That is 140 kills an hour at 80,000 (`kills.json`: xp 80000, 6.21 s a kill; the generator's delay 300 s and tick 60 s give each slot back every 360 s by the maps' respawn rule).

The live run (`cache/m6/sprint/run-fresh-r3/step3-levelup.log`, 2026-11-26T22:02:45Z to 2026-11-27T03:52:04Z) holds 1,162 `[fight] kill` lines, every one an Armored Tusker, in fight windows of 16,492 s in all: 253.6 kills an hour, 20.3 M XP an hour at 80,000. The first window, 732 s, ran at 211 kills an hour and the six long ones at 246 to 266. The median time between two kills was 11.1 s. The cycle lines agree: cycle 7 (03:45:00Z) reads kills=187, xp=14,963,302 (80,017 a kill), kills_per_h=201 and xp_per_h=16,047,424 over its 3,357 s with the trip. `cache/avatar/fresh/status.json` at 03:51:01Z reads xp_gained 100,273,758 in 21,759.6 s, 16.6 M an hour, with 1,264 kills and 7 trips. One quest reward is in it: 2,500,000 at 23:05:42Z. No other experience line is in the log, so the ranking leaves out no experience source; it leaves out kills.

The hold spot ran in report mode: `hold spot: mode=report spot=0x594801A3 ... walks_the_hold_would_not_make=307` at 03:41:05Z. She walked the tour over the Armory's 67 slots, and the ranking counts the 14 in line from one spot. A rate of 27.2 M an hour over 1.4 hours was reported for this run. It is not in these lines: no window is over 266 kills an hour (21.3 M).

**The same day, the reproduction and the Foundry.** `AutoGroundReproductionTests` over the 18 dungeon profiles: 257 of 314 derived section comparisons the same, the rest explained (session.md 217.3). Rules found by the diffs and built: the arrival's cell by ACE's landing rule (Crater Caves), the cells the no-go set cuts off (the two Temples), the tour by the walk where a jump is kept (the Abode, the Holding), a jump kept only where the walk needs it (the dens' and Crater Caves' pits reach nothing new), and boxes too close to pass between as one wall (the Barracks' three traps).

The Foundry's first draft named weenie 19130 as its entry: it shares the destination 0x545701C5 with 19715 and is placed nowhere. `GroundDraft.World` now prefers a placed entry and takes the one named.

The Foundry's first walk proof stopped at (110.07, -114.70, 0) in 0x54570197 on 42 of 47 legs: "no walkable ground within 0.6 m up or 1.8 m down". A bare body run south from y -110 at x 107.6, 108.5, 110, 111.5 and 112.4 stopped at y -114.12 to -114.13 each time, and one run north from (110, -120) in 0x54570198 stopped at y -115.61. The floors of both cells meet at y -115 (the map's `rooms`), so the opening is walled in the collision and open in the room graph. The world SQL places nothing there (`SELECT ... FROM landblock_instance WHERE landblock = 0x5457`: two generators, two exit portals, two hot spots, and the creatures). With the cell closed the second round arrived on every leg.

**2026-11-27, loading, the way in and the packs.** The first way in went by Kara, the shortest on foot. The travel file already holds the Town Network's portal to Fort Tethana, where another Foundry portal stands and where the Foundry's exits put her, so the search now prefers a chain already in the file, and the Foundry's route is the file's own to Fort Tethana with one run. A body ran all three legs on the dats: 84.6 m, 67.0 m and 209.4 m, each arrived clean.

The pack rule was first written as "every creature in a clear line must be one of the place's hits". That cut places for creatures the ranking only leaves out of her hour ("2 more in line pay too little a second"). `SpotRanking.Score` now hands back the shots it leaves out for their bursts, and the rule reads those. The architecture test refused a folder read inside the client library, so the game's host reads the files and supplies the texts.

`tools\auto-ground.ps1 -Her Qwinnie -Dungeon 5457 -Kit tusker-armory` read her newest run, `2411e05658aa` (03:41:16Z), not the 03:37Z run the first slice used. Its best Foundry spot is another room, and the generator dropped it for 4 unsafe shots of 15 in line. The ground it wrote, `cache/auto-ground/Qwinnie/15d564462918/auto-colossus-foundry-portal-5457`, has 10 tour cells, no hold spot, and a proof with no refusal.

**2026-11-27, why two runs four minutes apart ranked the Foundry differently.** Her bolts did not change: for all three statues the two runs' `kills.json` hold the same seconds a kill, the same share of bolts landed and the same spell. Her sheet differs only in enchantments (the two `sheet.json` files): the 03:41Z sheet no longer holds Major Piercing Ward (spell 2613, piercing damage times 0.85) or Armor Tinkering Expertise Self V (706), and holds Mana Renewal Self V (216) and Major Item Enchantment Aptitude (2516; Item Enchantment 323 to 333). What she loses a kill rose for the two kinds that pierce and stayed for the one that does not: the Grievver 45.0 to 47.6 health, the Shadow 76.3 to 79.0, the Virindi 26.4 both times. That moved packs across the bar of 1 fight in 100: a Grievver, a Shadow and two Virindi went from 1.0% not won to 4.0%, three Shadows from 0 to 1.0%, a Grievver and two Virindi from 0.5% to 2.5% (`packs.json`, `kills.json`, 200 fights each). The walk to the Shadows' rooms on the z 6 storey passes the first of those packs, so 0x545701ED, first at 59,953,510 XP an hour in the 03:37Z run, is in no place of the 03:41Z run's ten, and its first is 0x5457017C, 43,650,000, reached by a walk of 542 m round them. Each verdict is 200 seeded fights, so 1.0% is two fights and 4.0% eight.

**2026-11-27, the generated ground's picture.** `tools\auto-ground.ps1 -Her Qwinnie -Dungeon 5457 -Kit tusker-armory` now ends by drawing `<key>.svg` beside the profile (the world walk's `tours --tours-ground`). The generator's sources changed, so the Foundry's ground is in a new folder, `cache/auto-ground/Qwinnie/09c0eac52b9d/auto-colossus-foundry-portal-5457`, from the same run (`2411e05658aa`, level 68); its profile, cuts and proof came out as before, and the proof stands.

What the picture shows, each number read from the SVG's own text and checked against the profile and the `.txt`:

- 5 panels (z 18, 12, 6, 0 and -6); 10 tour stops in the profile's order: stop 1 in 0x545702F7 on z 18, stop 2 in 0x5457023A on z 6, stops 3 to 10 on z 0;
- the tour's legs 350 m in from the arrival and 760 m a round (the last stop back to the first is 292 m), no jump. The walk proof's body ran the ten legs from the arrival in 836.6 m (`.walk.txt`: 352.3 m to stop 1, 64.1 m the last); the picture's legs are the planned route between the rooms' frames (350 m to stop 1, 60 m the last), each within 5 m of the body's;
- no hold spot: the struck `H` stands at (95.5, -54.5) in 0x5457017C on z 0, with the `.txt`'s reason (4 of 15 in a clear line);
- the way out: `X` in 0x545701C7 on z 0, 29 m by the planned walk from the arrival (the profile's `from_arrival_m` 20.2 is the straight line);
- 3 no-go cells hatched (the two exits' cells 0x545701C7 and 0x5457030B, and 0x54570197, closed by the walk proof), and the 2 avoid boxes on z 0;
- 35 cut cells barred, the same 35 cells and reasons as the `.txt`'s `tour cut` lines: 7 on z 18, 10 on z 6, 9 on z 0 and 9 on z -6; 29 for the walk in, 1 for where she stands, 5 for a shot. None is a tour stop or a no-go cell.

Two of the cut cells, 0x5457016A and 0x5457018F on z 0, hold a waypoint of the tour's legs: both were cut for a shot that brings a pack, and she still walks through them (`TODO(auto-ground-leg-packs)`, session.md 217.2). The picture's line counts them and their hovers say so.

Looking at the first picture found one wrong label, on the hand grounds' pictures too: "1110 m a round" counted the 350 m from the arrival, which no later round walks. The line now gives the metres in and a round's apart. The maps run's file is not ranked (the ranking goes to the run's `spots` folder), so the picture's subtitle reads "not ranked yet" and draws no star; the hold spot it shows is the generator's.
**2026-11-27, the ranking against the live run: what her time was made of.** The Armory's log (`cache/m6/sprint/run-fresh-r3/step3-levelup.log`, 2026-11-26T22:02Z to 2026-11-27T03:52Z) holds 14 fights, from `the fight begins` to `the fight was asked to stop`. Their end lines sum to fight_s 16,598, kills 1,157, walks 314 and walk_s 2,042: 250.9 kills an hour and 14.35 s a kill. (The 1,162 kill lines of the earlier note include 5 of a fifteenth fight that had begun and not ended at 03:52:05Z.) Every 0.05 s of the 14 fights was given to one thing by the log's own lines: a cast from its `[cast] fight ...` end line back over the seconds it names, a corpse from `loot: plan` to `loot: closed`, a scroll from `read: the scroll` to `read: check after`, a walk from `run started name=ground-walk` to `run ended`; a cast wins over loot, loot over a walk.

| | Seconds | A kill |
|---|---|---|
| Openers (849 landed, 5.51 s each) | 4,706 | 4.07 |
| Bolts (1,666 landed, 2.72 s each; 58 at a target that died) | 4,747 | 4.10 |
| Heals (235 landed) | 897 | 0.78 |
| The stamina-to-mana press (129) and Revitalize (105) | 847 | 0.73 |
| Loot (1,128 corpses) | 1,407 | 1.22 |
| Looted scrolls read | 856 | 0.74 |
| Walks: to a seen creature 774, a timed return 270, a presumed slot 43, to loot 8 | 1,095 | 0.95 |
| The wait for the server's end of a pick-up before a walk | 119 | 0.10 |
| No line | 1,925 | 1.66 |

The seconds no line names sit round the loot: 746 gaps from one corpse's `loot: closed` to the next's `loot: plan` (1,208 s), 300 from a kill to its corpse's plan (597 s), and 289 from the last corpse to a walk (728 s, the waits among them). The runner's own `run_s` sums to 2,042 s over 312 walks and the spans from `run started` to `run ended` to 1,350 s, so 692 s, 2.22 s a walk, pass before a walk starts; 574 s of the no-line seconds are those. That leaves 1,352 s, 1.17 s a kill, where she stands. In those spans she moved 8,808 m, 6.53 m/s, and the log's 26 `her Run N: rate` lines give her run as 10.71 to 10.90 m/s.

The kill itself is not the simulator's. Of 1,155 targets she cast a bolt at, 854 got an opener first (665 Fire Vulnerability Other VI, 196 Inferno's Gift by first tries) and then 1.37 bolts; the 301 others got 1.89 bolts. The simulator's kill for an Armored Tusker is 6.24 s of Flame Arc VII with 0.59 s of recovery (`cache/dungeon-fit/runs/Qwinnie/12ecaa18340e/kills.json`, wcid 22611), and it casts no opener. 91% of her casts were chosen with the target within 5 m: the tuskers come to her, and she made 7 loot walks. The scripts and their output are `cache/auto-ground-rank/scripts/between_kills.py` and `kill_detail.py`, `between-kills.json` and `kill-detail.json`.

**The same day, the ways walked by a body.** The first check placed the body 0.8 m before a way's first point and stepped it across. It closed the Foundry's doorway both ways, and also the den's 0x01050119 to 0x01050104 and the Redoubt's 0x01630117 to 0x01630116: both run down a ramp, and the point 0.8 m back at the first point's height lies under the ramp's floor. The body is now placed at the way's own point and stepped back over the ground. The whole world then gave 405 stopped ways in 94 dungeons, 137 of them in one direction only, some with the body stuck where the step back had put it. So a second try starts at the point itself, a body-wide sweep must be stopped too, and a way is closed only when its way back is stopped as well. The final run: 570,626 ways walked, 138 closed in 29 dungeons, 90 stopped one way only, 101 where the sweep passes, 2,563 not placed. The Foundry's sisters carry such walls too: the Effigy Foundry (0x5459) 8 closed ways, the Mammet Foundry (0x5458) 4 and the Mannikin Foundry (0x545A) 4 (the run's `ways-closed.tsv`). The maps run took 3.2 minutes before (190 s of wall clock) and 3.1 after (185 s), by its own `maps ended` line both times, beside the live climb.

**The same day, the rankings before and after.** Both of the morning's runs were ranked again into `cache/auto-ground-rank/rank/` with their own `kills.json` and `packs.json`, at level 68. Each ranking took 15 to 16 s and asked about 4 to 6 packs the run had no verdict for, which the share rule judged. 369 dungeons she can run pay, where 370 did, and in 335 of them (336 for the second run) a round beats the best spot.

| | The 03:37Z run (`12ecaa18340e`) | The 03:41Z run (`2411e05658aa`) |
|---|---|---|
| Armory, before | spot 11,200,000, 29% busy, 43rd | spot 11,200,000, 29% busy, 44th |
| Armory, after | spot 11,200,000, 42% busy; round 23,185,089; 21st | spot 11,200,000, 42% busy; round 23,185,124 (8 stops, 29 slots, 190 m, 360 s, 290 kills an hour); 20th |
| Foundry, before | spot 0x545701ED 59,953,510, walk in 212 m; 1st | spot 0x5457017C 43,650,000, walk in 542 m; 1st |
| Foundry, unsafe shots out, old maps, no pace | the same spot, 59,953,510 | spot 0x54570196 25,575,000; round 43,509,224 (6 stops, 12 slots) |
| Foundry, with her pace, old maps | 54,327,012; no round beats it | spot 25,575,000; round 35,927,624 (4 stops, 10 slots) |
| Foundry, after, the maps rebuilt | 54,327,012, walk in 226 m; 1st | spot 0x545701B1 18,075,000; round 35,475,000 (5 stops, 8 slots, 203 m, 207 s, 120 kills an hour); 1st |

The Armory live: 250.9 kills an hour, 20.1 M XP an hour at 80,000 a kill. With the live kill's 2.85 s added to her standing seconds (`spots --pace=5.98,2.22,0.602`) the Armory's round is 243 kills and 19,474,481 XP an hour. The first run's Foundry spot 0x545701ED has no unsafe shot in line and stays first; its walk in now goes round the walled doorway. In the second run the old maps' walk to 0x54570196 went through the walled doorway (0x54570197 at 80 m from the arrival, 0x54570196 at 89 m). With it closed none of the rooms behind it is ranked, and the best spot is 0x545701B1, 33 m from the arrival.

**2026-11-28, the way-in walks.** Of Qwinnie's 392 open dungeons at level 80 (the run `45a6362763d5`, logs under `cache/auto-ground/batch-derived/`), 67 were refused for their way-in walk alone. Two causes were fixed: the travel file's bitmask range (19 overlays did not merge: `$.edges[n].bitmask: 829 is outside 0..255`; the file now takes every flag of ACE's PortalBitmask) and the stair search through the entrance caves (docs/wayfinding.md, "The other entrance caves"; 12 of the 26 `no-doorway-lane-reaches-the-goal`). The 67 run again from the branch (`cache/auto-ground/batch-way-in-walks/`, cache key `57d2af896a6d`): 20 stand, 47 stay refused by name. Their last failing leg, by cause:

| Cause | Dungeons | What it is |
|---|---|---|
| `no path: no-path` | 18 | the land: both ends on open nodes and no way between on the tiles (coral-caves-0033: from 0x49F00013 at z 170.0 to 'Undead Temple' in 0x49F10019 at z 6.08, 131.5 m apart; four ways in to 'Halls of Metos' at z 239.9 stop 353.2 m short at z 36.7). Not traced region by region |
| `no-doorway-lane-reaches-the-goal` | 17 | 10 a pit: the mouth is a rim round a hole (0xA8E00106: two sloping strips 0.5 and 0.6 m wide at z 28.4), and the room under it 5.2 m down (the Defiled Temple's 0xA8E00106 to 0x0105, 'Treacherous Tunnels Portal' 0xF4260104 to 0x0103); a drop is never walked. 4 a dungeon's own rooms in a landblock the search counts as surface (0x23840100, 0xC5A70102, 0x18B40102, 0x414B0103: no portal of them leads outside; `AutoGround.WayIn` takes every indoor cell of such a landblock for a building's). 2 the Olthoi Tunnel's 0x7F8F0123, behind holes and a doorway with no floor past it (0x7F8F010B to 0x010C, sill 127.48). 1 the Dungeon of Tatters' 0xB131011D, behind a doorway with no floor past it (0xB1310117 to 0x0116, sill 40.00, the portal at 29.6) |
| `goal-blocked` | 4 | the leg's goal is the portal's own origin, on a node the tile blocks: a building (Tainted Grotto 0xBE69002A, the nearest open node 5.0 m off; Ruschk Iceberg, a building over water with no open node within 3 m in height in 30 m) or a static (Cataracts of Sabella 0x32DE0033 and Coral Caves 0x4AF00015, 1.0 m off). The live hop walks to the portal's front, not its origin (`TravelLeg.HopFront`) |
| `start-blocked` | 3 | the portal's drop stands on a node the tile blocks: a building (0xA21E001A (83, 38), the nearest open node 9.0 m off) or a static (0x49B60008, 7.2 m) |
| `over-time` | 3 | a leg of 6,988 to 8,262 m walked that did not end in the proof's 900 s (empyrean-acid-propylaeum-526e, olthoi-tunnels-018d, renegade-fortress-6248) |
| the horizon wait | 1 | war-room-0010: landblock 0x197B not attached within 30 s |
| the overlay has no routes | 1 | hunter-s-leap-01c6, after its walks were refused (`TODO(auto-ground-way-in-start)`) |

The walk bench before and after the stair change (hubs-pilot, hops, dungeons-pilot, and the rooms run's 77 landblocks) gave the same verdicts and counts walk for walk.

**2026-11-28, the way-in proof walks where the live hop walks.** Round 2 of the rerun (`cache/auto-ground/batch-way-in-walks/round2/`, every run built from 179923340): the 20 that stood in round 1, and the 11 the proof change and the search fix touch (four `goal-blocked`, three `start-blocked`, four ways in that ended at a dungeon's own room). 20 stand; round 1's 20 less lost-garden-ruins-01b1, plus waterfall-cave-02d5.

- **lost-garden-ruins-01b1, refused.** Its chain is round 1's. Round 1 walked to the 'High Mountain Valley' portal's own origin in 0xB132010A; the live hop walks to its front, and both fronts it tries, facing (91.1, 18.9) and approach (88.1, 21.9), are refused `no-doorway-lane-reaches-the-goal` with and without the kept portals. The live hop fails there the same way.
- **The goal-blocked four.** Undead Temple and Ruschk Iceberg's chains now end at 'Coral Caves' 0x4AF00015, where both fronts the hop tries are `goal-blocked` too (the portal's own node is a static over water); Tainted Grotto's entry front (131.9, 42.0, 26.0) stands on a node the tile blocks (a building over water). Waterfall Cave stands.
- **The start-blocked three** (inner-dungeon-01a5 from 0x49B60008; linvak-tukal-entryway-029c and serac-vault-portal-0117 from 0xA21E001A): the drop stands on a node the tile blocks, a static at 0x49B60008 (the nearest open node 7.2 m off) and a building at 0xA21E001A (9.0 m off, the body 0.36 m over the terrain). The live planner snaps a blocked start to an open node only within one node (`PathPlanner.TrySnapStart`, `StartSnapNodes` 1), so the live walk is stuck there too: a real fault for her, not fixed here.
- **The search fault four.** black-spawn-den-0105 no longer walks to 0x23840100: its chains now fail in the Colossus Foundry (`portal-keep-off:Portal_to_Fort_Tethana: no way round it` from 0x545701C5). roots-of-the-deru-tree-00a8 fails at the Moarsmen Muck front, which no plan reaches with or without the kept portals, small-temple-02c0 at the Umbral Hall pit (0xE7200102), strange-swamp-temple-0086 with no route left after its refused walks.

The Holtburg place walks (the world walk's `places` verb on A8B3 to AAB5) on the branch's base 50f1ea72c and on 300f10620 are the same landblock for landblock; the walk bench's hubs-pilot, hops and dungeons-pilot and its rooms run likewise.

## The swordsman's heals ([hazzard.md](hazzard.md), "How he stays alive")

Three choices of the fighter were weighed by fights played offline, with the blows drawn at the rates `fight-sim matchup`
gives for the creature and his sheet. The programs are not in the repository, so the figures can be read here and not made
again by a command.

- **A kit that would take the last of his stamina** (1,000 fights): at level 12, with 30 uses and 60% of his health, seven
  Tusker Crimsonbacks (1627) on him killed him in 355 when he healed to the last of it, and in 63 when he swung on.
- **A stamina drink before the health drinks** (1,000 fights, with the hits that six Tusker Redeemers landed on him live): he
  died in 82 with the health drinks first and in 5 with the stamina drink first.
- **Health to Stamina Self in a fight** (3,000 fights a cell): stamina at 1 and nothing to drink, against Tusker Crimsonback
  at 12, Tusker Redeemer at 20 and 30 and Tusker Guard at 40 and 60; the percentage he dies in when he swings on, casts, or
  goes home by /lifestone:

| His own buffs, full health | One on him | Two | Three |
| --- | --- | --- | --- |
| 12 | 97, never castable, 83 | 99 and more in every way | 99 and more |
| 20 | 97, **45**, 58 | lost in every way | lost |
| 30 | **0.8**, 2.4, 5.1 | 73, **24**, 33 | 100, 76, **67** |
| 40 | **1.9**, 4.0, 32.6 | 97, **47**, 84 | 100, 99, 98.5 |
| 60 | **0**, 0.2, 1.3 | **0**, 3.5, 13.7 | **1.9**, 19, 37 |

Under the buff bot's round, from full health, he died in at most 1.6% of them by swinging on, at every level and count of
the table. A cast won there only at level 12 against three, from 85% of his health or less: 2.3% against 5.3%.

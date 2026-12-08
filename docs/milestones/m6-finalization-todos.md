# The M6 finalization effort: every TODO name in the code

Appendix B of [m6-finalization.md](m6-finalization.md). Each name is listed once, under the area of the folder where it first appears, with its tag count, its first place and the placement `m6-plan.md` section 9 or `m6-plan-history.md` gives it ("unplaced" when neither names it). Like every row of the finalization list, a placement here is the record, not an order, until the owner rules.

Generated from master 7c02b3973: 1445 TODO names in 4213 tags under src/, tests/, tools/ and server/.

### Buff bot (20 names)

| TODO name | Tags | First place | Placed by the plan |
|---|---|---|---|
| `bank-inscription-long` | 1 | `src/Lifestone.Client/Session/BuffBot/BankInscription.cs:154` | unplaced |
| `bank-inscription-material` | 2 | `src/Lifestone.Client/Session/BuffBot/BankInscription.cs:125` | unplaced |
| `bank-inscription-spell` | 1 | `src/Lifestone.Client/Session/BuffBot/BankInscription.cs:138` | unplaced |
| `m6-bank-credit-deposit` | 1 | `src/Lifestone.Client/Session/BuffBot/BotBankClerk.cs:71` | unplaced |
| `m6-bank-inscription-unread` | 1 | `src/Lifestone.Client/Session/BuffBot/BotBrainScenario.cs:975` | unplaced |
| `m6-bank-unknown-arrival` | 1 | `src/Lifestone.Client/Session/BuffBot/BotBrainScenario.cs:845` | m6-plan-history.md (named) |
| `m6-bank-unknown-giver` | 1 | `src/Lifestone.Client/Session/BuffBot/BotBrainScenario.cs:856` | m6-plan-history.md (named) |
| `m6-bot-creation-cost` | 1 | `src/Lifestone.Client/Session/BuffBot/BotKit.cs:135` | unplaced |
| `m6-bot-creation-credits` | 1 | `src/Lifestone.Client/Session/BuffBot/BotKit.cs:140` | unplaced |
| `m6-bot-kit-component` | 2 | `src/Lifestone.Client/Session/BuffBot/BotKit.cs:230` | unplaced |
| `m6-bot-kit-school` | 1 | `src/Lifestone.Client/Session/BuffBot/BotKit.cs:219` | unplaced |
| `m6-bot-kit-spell` | 1 | `src/Lifestone.Client/Session/BuffBot/BotKit.cs:213` | unplaced |
| `m6-bot-kit-step` | 1 | `src/Lifestone.Client/Session/BuffBot/BotKitScenario.cs:158` | unplaced |
| `m6-real-bot-capacity` | 1 | `src/Lifestone.Client/Session/BuffBot/BotBrainScenario.cs:1723` | m6-plan-history.md (named) |
| `m6-real-bot-spell` | 1 | `src/Lifestone.Client/Session/BuffBot/BotBrainScenario.cs:1376` | m6-plan-history.md (named) |
| `m6-real-bot-trip` | 1 | `tests/Lifestone.Client.Tests/Session/BuffBot/BotTripTests.cs:11` | unplaced |
| `m6-real-bot-trip-counter` | 4 | `src/Lifestone.Client/Session/BuffBot/BotBrainScenario.cs:58` | unplaced |
| `m6-real-bot-vitals` | 1 | `src/Lifestone.Client/Session/BuffBot/BotBrainScenario.cs:1393` | m6-plan-history.md (named) |
| `m6-real-bot-walk-back` | 1 | `src/Lifestone.Client/Session/BuffBot/BotBrainScenario.cs:302` | m6-plan-history.md (named) |
| `m7-bot-stat-names` | 2 | `src/Lifestone.Client/Session/BuffBot/BotItemStats.cs:14` | unplaced |

### Fight and vitals (172 names)

| TODO name | Tags | First place | Placed by the plan |
|---|---|---|---|
| `corpse-item-value` | 2 | `src/Lifestone.Client/Session/Mage/CorpseCoinRule.cs:133` | m6-plan-history.md (named) |
| `corpse-quest-item` | 2 | `src/Lifestone.Client/Session/Mage/CorpseCoinRule.cs:132` | m6-plan-history.md (named) |
| `dungeon-fit-build-held-rules` | 2 | `src/Lifestone.Client/Session/Mage/BuildGrowth.cs:117` | unplaced |
| `engine-bestiary-health-differs` | 3 | `src/Lifestone.Client/Session/Scenarios/FightScenario.Picker.cs:338` | unplaced |
| `engine-fullest-gather` | 1 | `src/Lifestone.Client/Session/Threat/ThreatBoard.cs:403` | unplaced |
| `engine-guard-over-subfight` | 7 | `src/Lifestone.Client/Session/Autopilot/AutopilotScenario.SubFightShadow.cs:10` | unplaced |
| `engine-health-attribution` | 3 | `src/Lifestone.Client/Session/Threat/HealthPicture.cs:81` | unplaced |
| `engine-keeper-burden` | 1 | `src/Lifestone.Client/Session/Mage/WearScore.cs:111` | unplaced |
| `engine-survival-flip` | 4 | `src/Lifestone.Client/Session/Autopilot/AutopilotScenario.SubFightWatch.cs:18` | unplaced |
| `engine-wear-terms` | 3 | `src/Lifestone.Client/Session/Mage/WornRestorer.cs:142` | unplaced |
| `f10-incoming-per-attacker` | 1 | `src/Lifestone.Client/Session/Mage/FightPicker.cs:56` | item 1 |
| `f10-picker-data` | 12 | `src/Lifestone.Client/Session/Mage/FightPicker.cs:514` | item 1 |
| `f10-stamina-drain-line` | 1 | `src/Lifestone.Client/Session/Scenarios/FightScenario.Picker.cs:726` | item 1 |
| `f10-target-attributes` | 4 | `src/Lifestone.Client/Session/Mage/FightPicker.cs:581` | item 3 (M6 3 doc, §9 "New in item 3": `f10-target-attributes |
| `f10-target-stamina` | 1 | `tests/Lifestone.Client.Tests/Session/Mage/FightTargetStaminaTests.cs:64` | item 3 (M6 3 doc, §9 "New in item 3": `f10-target-attributes |
| `f11-baseline` | 2 | `src/Lifestone.Client/Session/Mage/FightDebuffs.cs:304` | item 1 |
| `f11-maxhealth-formula` | 1 | `src/Lifestone.Client/Session/Mage/FightDebuffs.cs:300` | item 3 (M6 3 doc, §9 "New in item 3": `f10-target-attributes |
| `f11-unknown-kind` | 1 | `tests/Lifestone.Client.Tests/Session/Mage/FightDebuffsTests.cs:377` | item 1 |
| `f19-drain-wind-up-seconds` | 1 | `src/Lifestone.Client/Session/Vitals/MeasuredHeals.cs:154` | item 1 |
| `f19-trip-path-geometry` | 2 | `src/Lifestone.Client/Session/Mage/DeathHandler.cs:116` | item 4 |
| `f20-floor-unknown-health` | 1 | `src/Lifestone.Client/Session/Scenarios/FightScenario.Drain.cs:138` | item 3 (M6 3 doc, §9 "New in item 3": `f10-target-attributes |
| `f23-guard-nothing-paid` | 2 | `src/Lifestone.Client/Session/Vitals/RetreatRule.cs:10` | item 1 |
| `f23-refresh-abort` | 1 | `src/Lifestone.Client/Session/Scenarios/FightScenario.Refresh.cs:30` | item 1 |
| `fight-target-radius` | 1 | `src/Lifestone.Client/Session/Scenarios/FightScenario.cs:148` | item 1 |
| `gear-page-carried-effects` | 1 | `src/Lifestone.Client/Session/Mage/ArmourSheet.cs:31` | unplaced |
| `ground-plan-family` | 1 | `src/Lifestone.Client/Session/Scenarios/FightScenario.cs:862` | item 1 |
| `health-shadow-failed` | 3 | `src/Lifestone.Client/Session/Scenarios/FightScenario.HealthShadow.cs:51` | unplaced |
| `j4-kit-account` | 12 | `src/Lifestone.Client/Session/Mage/ComponentFloor.cs:14` | item 0 |
| `m3-bolt-light-short-flight` | 2 | `src/Lifestone.Client/Session/Scenarios/FightFrameSampler.cs:392` | unplaced |
| `m3-buff-armour-memory` | 7 | `src/Lifestone.Client/Session/Mage/ArmourBuffLedger.cs:35` | unplaced |
| `m3-buff-armour-surpassed` | 4 | `src/Lifestone.Client/Session/Mage/BuffCycle.cs:90` | unplaced |
| `m3-buff-rebuff-driver` | 3 | `src/Lifestone.Client/Session/Mage/BuffCycle.cs:716` | unplaced |
| `m3-buff-transfer-row` | 1 | `src/Lifestone.Client/Session/Mage/BuffCycle.cs:2410` | m6-plan-history.md (named) |
| `m3-buff-upgrade-skip` | 3 | `src/Lifestone.Client/Session/Mage/BuffCycle.cs:93` | unplaced |
| `m3-fight-left-floor` | 3 | `src/Lifestone.Client/Session/Scenarios/FightWalk.cs:1122` | unplaced |
| `m3-fight-leg` | 1 | `tests/Lifestone.Client.Tests/Session/FightLegRunnerTests.cs:546` | unplaced |
| `m3-fight-los-approximation` | 2 | `src/Lifestone.Client/Session/Scenarios/FightScenario.cs:1961` | unplaced |
| `m3-fight-los-radius` | 3 | `src/Lifestone.Client/Session/Scenarios/GameFightWalk.cs:189` | unplaced |
| `m3-fight-los-target-height` | 3 | `src/Lifestone.Client/Session/Scenarios/GameFightWalk.cs:189` | unplaced |
| `m3-fight-no-walker` | 9 | `src/Lifestone.Client/Session/Mage/DeathHandler.cs:2258` | unplaced |
| `m3-fight-target-name` | 1 | `src/Lifestone.Client/Session/Scenarios/FightTally.cs:169` | unplaced |
| `m3-stamina-regen-rate` | 1 | `tests/Lifestone.Client.Tests/Session/Mage/ScriptedCaster.cs:179` | m6-plan-history.md (named) |
| `m3-standin-magic-skill` | 4 | `src/Lifestone.Client/Session/Scenarios/FightOptions.cs:314` | unplaced |
| `m3-standin-spellbook-updates` | 1 | `src/Lifestone.Client/Session/Scenarios/FightScenario.cs:768` | unplaced |
| `m3-template-credits` | 2 | `src/Lifestone.Client/Session/Mage/MageTemplate.cs:254` | unplaced |
| `m3-volley-blast-levels` | 3 | `src/Lifestone.Client/Session/Mage/ArenaProfile.cs:72` | unplaced |
| `m3-xp-table` | 9 | `src/Lifestone.Client/Session/Scenarios/FighterBuildScenario.cs:190` | unplaced |
| `m4-buff-armour-relog-time` | 3 | `src/Lifestone.Client/Session/Mage/ArmourLedgerFileStore.cs:20` | unplaced |
| `m4-buff-driver-lane-holds` | 1 | `src/Lifestone.Client/Session/Mage/RebuffDriver.cs:49` | M7 |
| `m4-buff-ledger-hand-legs` | 2 | `src/Lifestone.Client/Session/Mage/RebuffHostLogic.cs:185` | M7 |
| `m4-death-start-at` | 1 | `tests/Lifestone.Client.Tests/Session/Mage/J2bDeathSeamTests.cs:50` | m6-plan-history.md (named) |
| `m4-death-trip-health` | 1 | `src/Lifestone.Client/Session/Mage/DeathHandler.cs:882` | unplaced |
| `m4-death-walkless-wait` | 7 | `src/Lifestone.Client/Session/Mage/DeathHandler.cs:260` | unplaced |
| `m4-fighter-components` | 3 | `src/Lifestone.Client/Session/Scenarios/FighterBuildScenario.cs:208` | m6-plan-history.md (named) |
| `m4-harm-heal-resist` | 7 | `src/Lifestone.Client/Session/Vitals/HarmHealScript.cs:83` | M7 |
| `m4-keeper-swap` | 5 | `src/Lifestone.Client/Session/Vitals/VitalsKeeper.cs:96` | unplaced |
| `m4-specialize-later` | 1 | `src/Lifestone.Client/Session/Scenarios/FighterBuildScenario.cs:722` | M7 |
| `m4-valuable-bonded-flag` | 1 | `tests/Lifestone.Client.Tests/Session/Mage/DeathDropModelTests.cs:441` | m6-plan-history.md (named) |
| `m5-attacker-reach` | 7 | `src/Lifestone.Client/Session/Scenarios/FightScenario.SelfDefence.cs:133` | item 6 |
| `m5-death-corpse-runner` | 3 | `src/Lifestone.Client/Session/Mage/DeathHandler.cs:56` | item 6 |
| `m5-death-rearm-standalone` | 6 | `src/Lifestone.Client/Session/Mage/DeathHandler.Replace.cs:87` | item 6 |
| `m5-defend-attacker-unseen` | 2 | `src/Lifestone.Client/Session/Scenarios/FightScenario.SelfDefence.cs:414` | item 6 |
| `m5-defend-step-spots` | 3 | `src/Lifestone.Client/Session/Scenarios/FightScenario.SelfDefence.cs:763` | item 6 |
| `m5-drain-cast-time` | 2 | `src/Lifestone.Client/Session/Scenarios/FightScenario.Drain.cs:444` | item 1 |
| `m5-drain-resistance-mods` | 3 | `src/Lifestone.Client/Session/Vitals/DrainPicker.cs:73` | item 1 |
| `m5-drain-target-stats` | 6 | `src/Lifestone.Client/Session/Scenarios/FightScenario.Drain.cs:144` | item 1 |
| `m5-drain-viii-row` | 2 | `src/Lifestone.Client/Session/Vitals/DrainPicker.cs:93` | M7 (`m6-trade-window`: LAN later) |
| `m5-floor-travel-spells` | 1 | `src/Lifestone.Client/Session/Mage/ComponentFloor.cs:15` | item 4 |
| `m5-keep-aside-spell-name` | 1 | `src/Lifestone.Client/Session/Scenarios/FightScenario.cs:507` | item 2 |
| `m5-leave-refresh-bound` | 2 | `src/Lifestone.Client/Session/Scenarios/FightScenario.Refresh.cs:970` | item 1 |
| `m5-loot-approach-trace` | 1 | `src/Lifestone.Client/Session/Scenarios/FightScenario.cs:5052` | item 2 |
| `m5-pack-short` | 9 | `src/Lifestone.Client/Session/Mage/PackLayout.cs:215` | item 2 |
| `m5-query-item-mana` | 1 | `src/Lifestone.Client/Session/Mage/WornManaWatch.cs:17` | item 2 |
| `m5-resupply-kept-list` | 4 | `src/Lifestone.Client/Session/Scenarios/FightScenario.cs:3886` | item 2 |
| `m5-ring-seed` | 1 | `src/Lifestone.Client/Session/Mage/WarSpellPicker.cs:217` | item 1 |
| `m5-self-equip-death-rewear` | 3 | `src/Lifestone.Client/Session/Mage/DeathHandler.cs:2576` | item 2 |
| `m5-self-equip-element` | 5 | `src/Lifestone.Client/Session/Mage/SelfEquip.cs:364` | item 2 |
| `m5-self-equip-skill-formula` | 2 | `src/Lifestone.Client/Session/Mage/SelfEquip.cs:45` | item 2 |
| `m5-self-equip-wield-type` | 4 | `src/Lifestone.Client/Session/Mage/SelfEquip.cs:559` | item 2 |
| `m5-stone-short` | 4 | `src/Lifestone.Client/Session/Mage/ItemManaKeeper.cs:217` | item 2 |
| `m5-war-pick-arc-line` | 4 | `src/Lifestone.Client/Session/Mage/EverySpellPlan.cs:294` | M7 (`m6-trade-window`: LAN later) |
| `m5-war-pick-data` | 1 | `src/Lifestone.Client/Session/Scenarios/FightScenario.WarPick.cs:379` | item 1 |
| `m5-war-pick-radius` | 1 | `src/Lifestone.Client/Session/Mage/WarSpellPicker.cs:185` | item 1 |
| `m6-armor-buffs-live` | 2 | `src/Lifestone.Client/Session/Mage/ArmorReport.cs:22` | m6-plan-history.md (named) |
| `m6-armour-base-unread` | 3 | `src/Lifestone.Client/Session/Mage/ArmourBase.cs:56` | unplaced |
| `m6-armour-file` | 2 | `src/Lifestone.Client/Session/Mage/ArmourSet.cs:141` | unplaced |
| `m6-armour-floor-vendor` | 3 | `src/Lifestone.Client/Session/Mage/DeathHandler.Replace.cs:66` | unplaced |
| `m6-assume-health-den` | 1 | `src/Lifestone.Client/Session/Scenarios/FightScenario.Health.cs:104` | unplaced |
| `m6-attack-timing-approximate` | 1 | `src/Lifestone.Client/Session/Vitals/AttackTiming.cs:233` | unplaced |
| `m6-bolt-element-caster-mod` | 3 | `src/Lifestone.Client/Session/Mage/BoltElement.cs:34` | unplaced |
| `m6-bolt-element-caster-unread` | 3 | `src/Lifestone.Client/Session/Mage/CasterWar.cs:80` | unplaced |
| `m6-bolt-line-vii` | 3 | `src/Lifestone.Client/Session/Mage/SpellPlan.cs:192` | m6-plan-history.md (named) |
| `m6-bolt-speed-unread` | 2 | `src/Lifestone.Client/Session/Scenarios/FightScenario.BoltStruck.cs:20` | unplaced |
| `m6-buff-line-category` | 2 | `src/Lifestone.Client/Session/Mage/BuffCycle.cs:3138` | unplaced |
| `m6-burn-plan-account` | 2 | `src/Lifestone.Client/Session/Mage/BurnPlan.cs:156` | unplaced |
| `m6-buy-trip-autopilot` | 2 | `src/Lifestone.Client/Session/Scenarios/FightScenario.cs:1439` | m6-plan-history.md (named) |
| `m6-cantrip-target-unread` | 3 | `src/Lifestone.Client/Session/Mage/CantripJudge.cs:87` | unplaced |
| `m6-caster-bolt-unread` | 5 | `src/Lifestone.Client/Session/Mage/CasterTerms.cs:166` | unplaced |
| `m6-caster-cleave-under-vuln` | 2 | `src/Lifestone.Client/Session/Mage/BoltElement.cs:38` | unplaced |
| `m6-climber-creation-cost` | 2 | `src/Lifestone.Client/Session/Mage/MageTemplate.cs:697` | unplaced |
| `m6-combine-unanswered` | 1 | `src/Lifestone.Client/Session/Scenarios/FightScenario.Combine.cs:231` | unplaced |
| `m6-component-unstocked` | 3 | `src/Lifestone.Client/Session/Mage/LogisticsCounters.cs:1785` | m6-plan-history.md (named) |
| `m6-creature-attack-unknown` | 2 | `src/Lifestone.Client/Session/Vitals/FightLines.cs:134` | unplaced |
| `m6-creature-life-spells` | 3 | `src/Lifestone.Client/Session/Vitals/AttackTiming.cs:230` | unplaced |
| `m6-creature-mana` | 2 | `src/Lifestone.Client/Session/Vitals/AttackTiming.cs:239` | unplaced |
| `m6-creature-regen` | 1 | `src/Lifestone.Client/Session/Vitals/KnownTargetHealth.cs:162` | unplaced |
| `m6-creature-spell-attack` | 1 | `src/Lifestone.Client/Session/Vitals/CreatureFacts.cs:92` | unplaced |
| `m6-death-fight-outside-ground` | 4 | `src/Lifestone.Client/Session/Mage/DeathHandler.cs:2693` | unplaced |
| `m6-death-outdoor-kit` | 5 | `src/Lifestone.Client/Session/Mage/DeathHandler.cs:618` | m6-plan-history.md (named) |
| `m6-debuff-line-vii` | 1 | `src/Lifestone.Client/Session/Mage/ScrollKeepRule.cs:77` | m6-plan-history.md (named) |
| `m6-defence-drop-loop` | 3 | `src/Lifestone.Client/Session/Scenarios/FightScenario.SelfDefence.cs:1210` | unplaced |
| `m6-defence-mods` | 1 | `src/Lifestone.Client/Session/Vitals/DefenceRead.cs:22` | unplaced |
| `m6-drain-resist-profile` | 1 | `src/Lifestone.Client/Session/Scenarios/FightScenario.Health.cs:205` | unplaced |
| `m6-every-spell-table` | 2 | `src/Lifestone.Client/Session/Mage/EverySpellPlan.cs:59` | unplaced |
| `m6-fight-lines-damage-types` | 1 | `src/Lifestone.Client/Session/Mage/ArmorReport.cs:212` | unplaced |
| `m6-fight-no-target-margin` | 3 | `src/Lifestone.Client/Session/Scenarios/FightOptions.cs:100` | m6-plan-history.md (named) |
| `m6-fight-wear-judge` | 1 | `src/Lifestone.Client/Session/Mage/PackRoom.cs:144` | unplaced |
| `m6-first-tie-walk` | 29 | `src/Lifestone.Client/Session/Mage/DeathHandler.cs:37` | item 4 |
| `m6-foci-augmentation` | 1 | `src/Lifestone.Client/Session/Mage/AccountFormula.cs:13` | m6-plan-history.md (named) |
| `m6-gate-recast-spell` | 1 | `src/Lifestone.Client/Session/Mage/RungGateRule.cs:281` | unplaced |
| `m6-ground-kind-counts` | 3 | `src/Lifestone.Client/Session/Mage/CastElement.cs:25` | unplaced |
| `m6-heal-self-vii-seconds` | 1 | `src/Lifestone.Client/Session/Vitals/MeasuredHeals.cs:261` | unplaced |
| `m6-health-armour-unread` | 2 | `src/Lifestone.Client/Session/Mage/XpSpendRule.cs:386` | unplaced |
| `m6-health-floor-name` | 1 | `src/Lifestone.Client/Session/Mage/XpSpendRule.cs:420` | m6-plan-history.md (named) |
| `m6-health-floor-unread` | 2 | `src/Lifestone.Client/Session/Mage/XpSpendRule.cs:414` | m6-plan-history.md (named) |
| `m6-hour-load-route-jumps` | 5 | `src/Lifestone.Client/Session/Mage/CycleLoad.cs:163` | unplaced |
| `m6-hunt-stock-other-casts` | 1 | `src/Lifestone.Client/Session/Mage/HuntBurnModel.cs:30` | unplaced |
| `m6-leather-file` | 2 | `src/Lifestone.Client/Session/Mage/LeatherSet.cs:172` | unplaced |
| `m6-leather-towns` | 1 | `src/Lifestone.Client/Session/Mage/LeatherSet.cs:41` | unplaced |
| `m6-life-through-line` | 1 | `src/Lifestone.Client/Session/Scenarios/FightScenario.LifeThrough.cs:492` | unplaced |
| `m6-life-through-mana` | 1 | `src/Lifestone.Client/Session/Scenarios/FightScenario.LifeThrough.cs:408` | unplaced |
| `m6-line-first-unsearched` | 1 | `src/Lifestone.Client/Session/Scenarios/FightScenario.SelfDefence.cs:1030` | unplaced |
| `m6-lore-unread` | 1 | `src/Lifestone.Client/Session/Mage/LoreSpend.cs:32` | unplaced |
| `m6-mana-dance-net-yield` | 1 | `src/Lifestone.Client/Session/Mage/BuffCycle.cs:2295` | m6-plan-history.md (named) |
| `m6-no-stone-vendor` | 7 | `src/Lifestone.Client/Session/Mage/CasterManaRule.cs:86` | m6-plan-history.md (named) |
| `m6-one-pass-duration-aug` | 1 | `src/Lifestone.Client/Session/Mage/BuffCycle.cs:1364` | unplaced |
| `m6-outdoor-band-level` | 1 | `src/Lifestone.Client/Session/Scenarios/FightScenario.Outdoor.cs:43` | m6-plan-history.md (named) |
| `m6-outdoor-floor-spots` | 1 | `src/Lifestone.Client/Session/Scenarios/OutdoorFightWalk.cs:31` | m6-plan-history.md (named) |
| `m6-outdoor-height` | 1 | `src/Lifestone.Client/Session/Scenarios/OutdoorFightWalk.cs:223` | m6-plan-history.md (named) |
| `m6-outdoor-line` | 2 | `src/Lifestone.Client/Session/Scenarios/OutdoorFightWalk.cs:27` | m6-plan-history.md (named) |
| `m6-outdoor-line-objects` | 1 | `src/Lifestone.Client/Session/Scenarios/OutdoorFightWalk.cs:116` | m6-plan-history.md (named) |
| `m6-outskirts-damage-types` | 6 | `src/Lifestone.Client/Session/Mage/ArmourBanes.cs:80` | m6-plan-history.md (named) |
| `m6-pack-rule-unknown` | 4 | `src/Lifestone.Client/Session/Mage/FociComponents.cs:155` | unplaced |
| `m6-pick-priced-loop` | 2 | `src/Lifestone.Client/Session/Scenarios/FightScenario.PickGate.cs:49` | unplaced |
| `m6-press-reach-top` | 1 | `tests/Lifestone.Client.Tests/Session/Vitals/ArmourRecastUpkeepTests.cs:69` | unplaced |
| `m6-regen-categories` | 1 | `src/Lifestone.Client/Session/Vitals/VitalsPolicy.cs:329` | unplaced |
| `m6-rest-dance-boost` | 1 | `src/Lifestone.Client/Session/Scenarios/FightScenario.RestDance.cs:231` | unplaced |
| `m6-rest-dance-seconds` | 3 | `src/Lifestone.Client/Session/Vitals/PullRestSpells.cs:105` | unplaced |
| `m6-rest-lie-echo` | 4 | `src/Lifestone.Client/Session/Vitals/RestPose.cs:167` | m6-plan-history.md (named) |
| `m6-revitalize-by-36` | 2 | `src/Lifestone.Client/Session/Vitals/VitalsKeeper.cs:560` | unplaced |
| `m6-run-burden-unread` | 1 | `src/Lifestone.Client/Session/Mage/RunSpend.cs:281` | unplaced |
| `m6-run-unread` | 1 | `src/Lifestone.Client/Session/Mage/RunSpend.cs:288` | unplaced |
| `m6-run-walk-unmeasured` | 7 | `src/Lifestone.Client/Session/Mage/RunSpend.cs:208` | unplaced |
| `m6-scrivener-town-network` | 4 | `src/Lifestone.Client/Session/Mage/ScrivenerLearnPlan.cs:31` | m6-plan-history.md (named) |
| `m6-stamina-boost-mod` | 3 | `src/Lifestone.Client/Session/Scenarios/FightScenario.ManaLoop.cs:398` | unplaced |
| `m6-stamina-dance-refill-hook` | 1 | `src/Lifestone.Client/Session/Vitals/ManaOrder.cs:141` | unplaced |
| `m6-strength-burden-unread` | 4 | `src/Lifestone.Client/Session/Mage/XpSpendRule.cs:334` | m6-plan-history.md (named) |
| `m6-taper-player-setting` | 1 | `src/Lifestone.Client/Session/Mage/SelfBuffCutover.cs:51` | unplaced |
| `m6-target-attack-skill` | 2 | `src/Lifestone.Client/Session/Mage/FightPicker.cs:591` | m6-plan.md section 9 (named) |
| `m6-town-stock-spell-table` | 3 | `src/Lifestone.Client/Session/Mage/TownStock.cs:313` | unplaced |
| `m6-travel-drain-through` | 1 | `src/Lifestone.Client/Session/Vitals/LifeStrike.cs:24` | unplaced |
| `m6-wall-stay-no-leg` | 1 | `src/Lifestone.Client/Session/Scenarios/FightScenario.WallStay.cs:117` | m6-plan-history.md (named) |
| `m6-wall-stay-no-position` | 1 | `src/Lifestone.Client/Session/Scenarios/FightScenario.WallStay.cs:104` | m6-plan-history.md (named) |
| `m6-wall-stay-no-spot` | 1 | `src/Lifestone.Client/Session/Scenarios/FightScenario.WallStay.cs:110` | m6-plan-history.md (named) |
| `m6-wield-skill` | 3 | `src/Lifestone.Client/Session/Mage/WieldSpend.cs:59` | unplaced |
| `nav-creature-radius-host` | 2 | `src/Lifestone.Client/Session/Scenarios/GameFightWalk.cs:42` | unplaced |
| `outfit-field-no-journey` | 1 | `src/Lifestone.Client/Session/Scenarios/FightScenario.OutfitField.cs:26` | unplaced |
| `pilot-fight-walks` | 2 | `src/Lifestone.Client/Session/Scenarios/FightWalk.cs:1006` | unplaced |
| `rating-damage-rating` | 2 | `src/Lifestone.Client/Session/Mage/CasterWar.cs:86` | unplaced |
| `rung-gate-line` | 3 | `src/Lifestone.Client/Session/Mage/RungGateRule.cs:105` | m6-plan-history.md (named) |
| `stamina-leg-jumps` | 2 | `src/Lifestone.Client/Session/Vitals/RestPolicy.cs:21` | unplaced |
| `survival-shadow-failed` | 3 | `src/Lifestone.Client/Session/Scenarios/FightScenario.SurvivalShadow.cs:456` | unplaced |

### Fight and vitals (fighters) (14 names)

| TODO name | Tags | First place | Placed by the plan |
|---|---|---|---|
| `m4-archer-resist-cold` | 1 | `src/Lifestone.Client/Session/Fighter/FighterTemplate.cs:506` | m6-plan-history.md (named) |
| `m4-belt-cell-objects` | 1 | `tests/Lifestone.Client.Tests/Session/Fighter/HuntGroundDatTests.cs:13` | unplaced |
| `m4-belt-cell-terrain` | 4 | `src/Lifestone.Client/Session/Fighter/HuntGround.cs:10` | unplaced |
| `m4-caster-value` | 4 | `src/Lifestone.Client/Session/Fighter/FighterKit.cs:234` | item 2 |
| `m4-frost-arrow-burden` | 1 | `src/Lifestone.Client/Session/Fighter/FighterKit.cs:104` | m6-plan-history.md (named) |
| `m4-heal-skill-read` | 5 | `src/Lifestone.Client/Session/Fighter/RecoveryRules.cs:100` | unplaced |
| `m4-healing-minlevel` | 4 | `src/Lifestone.Client/Session/Fighter/FighterTemplate.cs:44` | M7 |
| `m4-hunt-infight-heal` | 5 | `src/Lifestone.Client/Session/Fighter/RecoveryRules.cs:115` | unplaced |
| `m4-hunt-recovery` | 3 | `src/Lifestone.Client/Session/Fighter/RecoveryRules.cs:105` | unplaced |
| `m4-kit-itemtype` | 2 | `src/Lifestone.Client/Session/Fighter/FighterKit.cs:73` | M7 |
| `m4-magic-skill` | 1 | `src/Lifestone.Client/Session/Fighter/FighterTemplate.cs:831` | m6-plan-history.md (named) |
| `m4-template-attribute` | 2 | `src/Lifestone.Client/Session/Fighter/FighterTemplate.cs:867` | item 0 |
| `m4-template-skill` | 2 | `src/Lifestone.Client/Session/Fighter/FighterTemplate.cs:548` | item 0 |
| `m4-template-vital` | 1 | `src/Lifestone.Client/Session/Fighter/FighterTemplate.cs:874` | m6-plan-history.md (named) |

### Gear, loot and supplies (49 names)

| TODO name | Tags | First place | Placed by the plan |
|---|---|---|---|
| `engine-armour-rule-unmet-zero` | 1 | `tests/Lifestone.Client.Tests/Session/Quartermaster/WearWhatWorksTests.cs:461` | unplaced |
| `engine-gear-return-unlit-guard` | 2 | `src/Lifestone.Client/Session/Mage/GearReturn.cs:162` | unplaced |
| `engine-sale-copies` | 7 | `src/Lifestone.Client/Session/Quartermaster/SaleDesk.cs:10` | unplaced |
| `engine-trip-floor-statements` | 3 | `src/Lifestone.Client/Session/Quartermaster/TripDesk.cs:120` | unplaced |
| `engine-wear-bolt-chance` | 1 | `src/Lifestone.Client/Session/Quartermaster/Wardrobe.cs:43` | unplaced |
| `f16-drain-one-supplies` | 2 | `src/Lifestone.Client/Session/Mage/GearKit.cs:596` | item 1 |
| `gear-keep-utility-source` | 2 | `src/Lifestone.Client/Session/Quartermaster/GearKeep.cs:150` | unplaced |
| `gear-keep-utility-worth` | 1 | `src/Lifestone.Client/Session/Quartermaster/GearKeep.cs:147` | unplaced |
| `gear-keep-villa-jewellery` | 2 | `src/Lifestone.Client/Session/Quartermaster/GearKeep.cs:153` | unplaced |
| `loot-table-missing` | 1 | `src/Lifestone.Client/Session/Mage/LootTable.cs:288` | unplaced |
| `m3-cast-mana-unknown` | 2 | `src/Lifestone.Client/Session/Scenarios/GearScenario.cs:817` | unplaced |
| `m3-kit-burdens` | 1 | `src/Lifestone.Client/Session/Mage/GearKit.cs:106` | unplaced |
| `m3-kit-foci` | 1 | `src/Lifestone.Client/Session/Mage/GearKit.cs:96` | unplaced |
| `m4-gear-mana-reactivate` | 4 | `src/Lifestone.Client/Session/Fighter/GearRecharge.cs:20` | item 2 |
| `m4-hunt-pack-full` | 4 | `src/Lifestone.Client/Session/Fighter/CorpseLooter.cs:130` | M7 |
| `m4-loot-merge-stacks` | 4 | `src/Lifestone.Client/Session/Fighter/CorpseLooter.cs:34` | item 2 |
| `m4-loot-rules-shop-mask` | 1 | `src/Lifestone.Client/Session/Fighter/LootRules.cs:83` | unplaced |
| `m5-loot-value-unknown` | 6 | `src/Lifestone.Client/Session/Mage/MageLootRules.cs:17` | item 2 |
| `m5-no-caster` | 1 | `src/Lifestone.Client/Session/Mage/GearFloor.cs:72` | item 2 |
| `m6-armour-profile-unread` | 1 | `src/Lifestone.Client/Session/Mage/GearScore.cs:818` | m6-plan-history.md (named) |
| `m6-caster-damage-linear` | 1 | `src/Lifestone.Client/Session/Mage/GearScore.cs:455` | unplaced |
| `m6-caster-element-blind` | 2 | `src/Lifestone.Client/Session/Quartermaster/Wardrobe.cs:256` | unplaced |
| `m6-caster-fold-unread` | 1 | `src/Lifestone.Client/Session/Mage/GearScore.cs:956` | unplaced |
| `m6-gear-unlit-cause` | 1 | `src/Lifestone.Client/Session/Scenarios/FightScenario.LootGear.cs:372` | unplaced |
| `m6-ground-damage-types` | 8 | `src/Lifestone.Client/Session/Mage/GearScore.cs:96` | m6-plan.md section 9 (named) |
| `m6-kit-account-gap-text` | 1 | `tests/Lifestone.Client.Tests/Session/Mage/GearKitTests.cs:113` | m6-plan.md section 9 (named) |
| `m6-kit-weenie` | 4 | `src/Lifestone.Client/Session/Mage/GearKit.cs:347` | item 0 |
| `m6-lockpick-note-mask` | 4 | `src/Lifestone.Client/Session/Housing/LockpickBuyStation.cs:82` | unplaced |
| `m6-loopback-burrow-kit` | 5 | `src/Lifestone.Client/Session/Mage/GearKit.cs:342` | m6-plan-history.md (named) |
| `m6-no-gauntlet-vendor` | 4 | `src/Lifestone.Client/Session/Mage/GearFloor.cs:264` | m6-plan-history.md (named) |
| `m6-no-robe-vendor` | 1 | `src/Lifestone.Client/Session/Mage/GearFloor.cs:242` | m6-plan-history.md (named) |
| `m6-returns-file` | 5 | `src/Lifestone.Client/Session/Mage/GearReturn.cs:68` | m6-plan-history.md (named) |
| `m6-robe-coverage` | 1 | `src/Lifestone.Client/Session/Mage/GearFloor.cs:318` | unplaced |
| `m7-partial-keep` | 3 | `src/Lifestone.Client/Session/Quartermaster/VendorCounter.cs:48` | unplaced |
| `outfit-exact-death` | 1 | `src/Lifestone.Client/Session/Quartermaster/OutfitScore.cs:110` | unplaced |
| `outfit-exact-off-thread` | 1 | `src/Lifestone.Client/Session/Quartermaster/OutfitScore.cs:344` | unplaced |
| `outfit-field-late` | 1 | `src/Lifestone.Client/Session/Quartermaster/OutfitField.cs:85` | unplaced |
| `outfit-field-no-quiet` | 1 | `src/Lifestone.Client/Session/Quartermaster/OutfitField.cs:82` | unplaced |
| `outfit-max-sets` | 2 | `src/Lifestone.Client/Session/Quartermaster/OutfitSearch.cs:252` | unplaced |
| `outfit-outdoor-no-dungeon-ahead` | 1 | `src/Lifestone.Client/Session/Quartermaster/OutfitScoreDesk.cs:92` | unplaced |
| `outfit-reach-spend-share` | 2 | `src/Lifestone.Client/Session/Quartermaster/OutfitSearch.cs:255` | unplaced |
| `outfit-score-late` | 1 | `src/Lifestone.Client/Session/Quartermaster/OutfitScoreDesk.cs:186` | unplaced |
| `outfit-score-no-rating-desk` | 1 | `src/Lifestone.Client/Session/Quartermaster/OutfitScoreDesk.cs:180` | unplaced |
| `outfit-search-late` | 1 | `src/Lifestone.Client/Session/Quartermaster/OutfitSearch.cs:249` | unplaced |
| `outfit-tool-wear` | 1 | `tests/Lifestone.Client.Tests/Session/Quartermaster/OutfitScoreCalibrationTests.cs:78` | unplaced |
| `villa-more-houses` | 6 | `src/Lifestone.Client/Session/Housing/RentStation.cs:93` | unplaced |
| `villa-retail-slumlord-drop` | 1 | `src/Lifestone.Client/Session/Housing/GuardianWindowModel.cs:41` | unplaced |
| `villa-shivering-igloo-walk` | 5 | `src/Lifestone.Client/Session/Housing/VillaFacts.cs:239` | unplaced |
| `villa-station-step` | 2 | `src/Lifestone.Client/Session/Housing/VillaSchedule.cs:589` | unplaced |

### HUD, panels and gear page (31 names)

| TODO name | Tags | First place | Placed by the plan |
|---|---|---|---|
| `allegiance-swear-playcheck` | 2 | `src/Lifestone.Game/scripts/Session/PlayChecks.PanelS07.cs:107` | unplaced |
| `g5-w10-sounds` | 1 | `src/Lifestone.Game/scripts/Session/PlayMode.cs:387` | unplaced |
| `g6-portal-fallback` | 2 | `src/Lifestone.Game/scripts/Session/PlayMode.cs:442` | unplaced |
| `m3-buff-leg-options` | 1 | `src/Lifestone.Game/scripts/Session/BuffLegRunner.cs:27` | unplaced |
| `m3-standin-bars-live` | 1 | `src/Lifestone.Game/scripts/Session/PlayChecks.PanelC2.cs:86` | unplaced |
| `m4-journey-station-frames` | 1 | `src/Lifestone.Game/scripts/Session/JourneyLegRunner.StationShots.cs:21` | unplaced |
| `m4-playcheck-hold-caster` | 2 | `src/Lifestone.Game/scripts/Session/PlayChecks.Modes.cs:28` | m6-plan-history.md (named) |
| `m4-playcheck-stow-held` | 1 | `src/Lifestone.Game/scripts/Session/PlayChecks.Modes.cs:73` | m6-plan-history.md (named) |
| `m4-powerbar-frame-live` | 7 | `src/Lifestone.Game/scripts/Session/PlayChecks.PanelC1.cs:17` | M7 |
| `m5-autopilot-chat-missing` | 1 | `src/Lifestone.Game/scripts/Session/AutopilotHost.cs:812` | item 6 |
| `m6-menu-timers-file` | 1 | `src/Lifestone.Game/scripts/Session/AutopilotHost.cs:640` | unplaced |
| `m6-menu-timers-guid` | 1 | `src/Lifestone.Game/scripts/Session/AutopilotHost.cs:635` | m6-plan-history.md (named) |
| `m6-onscreen-record-go` | 1 | `src/Lifestone.Game/scripts/Session/ClimberStartRunner.cs:309` | unplaced |
| `m7-bot-stale-s` | 2 | `src/Lifestone.Mcp/Run/BotFolder.cs:16` | unplaced |
| `m7-digest-cap` | 1 | `src/Lifestone.Mcp/Tools/McpTools.cs:51` | unplaced |
| `m7-digest-value-chars` | 1 | `src/Lifestone.Mcp/Tools/McpTools.cs:93` | unplaced |
| `m7-instr-after` | 1 | `tests/Lifestone.Mcp.Tests/DigestS2Tests.cs:433` | unplaced |
| `m7-instr-keep` | 1 | `tests/Lifestone.Mcp.Tests/DigestS2Tests.cs:428` | unplaced |
| `m7-instr-pin` | 1 | `tests/Lifestone.Mcp.Tests/DigestS2Tests.cs:428` | unplaced |
| `m7-log-flush-s` | 1 | `src/Lifestone.Game/scripts/Session/AutopilotHost.Steer.cs:36` | unplaced |
| `m7-mcp-budgets` | 1 | `src/Lifestone.Mcp/Tools/Budget.cs:13` | unplaced |
| `m7-mcp-capture` | 2 | `src/Lifestone.Mcp/Tools/McpTools.Act.cs:551` | unplaced |
| `m7-mcp-instruct-wait` | 1 | `src/Lifestone.Mcp/Tools/McpTools.Act.cs:24` | unplaced |
| `m7-mcp-poll-ms` | 1 | `src/Lifestone.Mcp/Tools/McpTools.Act.cs:29` | unplaced |
| `m7-mcp-stale-s` | 2 | `src/Lifestone.Mcp/Run/InboxWriter.cs:57` | unplaced |
| `m7-mcp-take-by` | 1 | `src/Lifestone.Mcp/Run/InboxWriter.cs:43` | unplaced |
| `m7-mcp-wait-cap` | 1 | `src/Lifestone.Mcp/Tools/McpTools.Act.cs:32` | unplaced |
| `paperdoll-standin-priority` | 3 | `src/Lifestone.Game/scripts/Session/PlayChecks.PanelS16.cs:18` | unplaced |
| `q7-item-palette-base` | 1 | `src/Lifestone.Game/scripts/Session/PlayChecks.HumanLooks.cs:84` | m6-plan-history.md (named) |
| `server-particle-meshes-counter` | 2 | `src/Lifestone.Game/scripts/Session/LoginCheckRunner.cs:690` | unplaced |
| `throwaway-standin` | 2 | `src/Lifestone.Game/scripts/Session/PlayChecks.Throwaway.cs:15` | unplaced |

### Other client code (85 names)

| TODO name | Tags | First place | Placed by the plan |
|---|---|---|---|
| `ambient-constant-defaults` | 2 | `src/Lifestone.Client/Audio/AmbientSoundPlayer.cs:65` | unplaced |
| `ambient-seen-outside` | 3 | `src/Lifestone.Client/Audio/AmbientSoundPlayer.cs:63` | M7 |
| `audio` | 10 | `src/Lifestone.Client/Audio/PcmStreams.cs:32` | unplaced |
| `auto-ground-leave-by-recall` | 4 | `src/Lifestone.Client/Options/OptionCatalog.Autopilot.cs:57` | unplaced |
| `auto-ground-load-headless` | 2 | `src/Lifestone.Headless/Program.cs:182` | unplaced |
| `barber-standin-hook` | 4 | `src/Lifestone.Client/Play/StandInDatBarber.cs:38` | unplaced |
| `book-page-version` | 3 | `src/Lifestone.Net/Messages/Writing/BookCodecs.cs:17` | unplaced |
| `cam-aspect-unverified` | 1 | `src/Lifestone.Client/Camera/RetailLens.cs:10` | unplaced |
| `camera` | 3 | `src/Lifestone.Client/Camera/CameraBindings.cs:19` | unplaced |
| `effects` | 2 | `src/Lifestone.Client/Effects/SpellStage.cs:265` | unplaced |
| `engine-bestiary-awareness` | 2 | `src/Lifestone.Client/Session/Bestiary/CreatureCapabilities.cs:170` | unplaced |
| `engine-bestiary-heartbeat` | 1 | `tests/Lifestone.Client.Tests/Session/Bestiary/CreatureBehaviourTests.cs:269` | unplaced |
| `engine-bestiary-run` | 2 | `src/Lifestone.Client/Session/Bestiary/CreatureCapabilities.cs:151` | unplaced |
| `engine-bestiary-unknown-kind` | 21 | `src/Lifestone.Client/Session/Bestiary/KindNumbers.cs:8` | unplaced |
| `engine-headless-climb-live` | 2 | `src/Lifestone.Client/Session/Hosting/HeadlessAutopilotScenario.cs:21` | unplaced |
| `engine-headless-menu-input` | 1 | `src/Lifestone.Client/Session/Hosting/HeadlessAutopilotKits.cs:96` | unplaced |
| `footstep-sound-table` | 5 | `src/Lifestone.Client/Audio/SoundHookRouter.cs:139` | unplaced |
| `g5-camera-map-view` | 1 | `src/Lifestone.Client/Camera/ChaseCameraModel.cs:379` | unplaced |
| `g5-camera-overhead` | 1 | `src/Lifestone.Client/Camera/ChaseCameraModel.cs:369` | unplaced |
| `g5-camera-slope` | 4 | `src/Lifestone.Client/Camera/ChaseCameraModel.cs:230` | unplaced |
| `g6-arrival-position` | 1 | `src/Lifestone.Client/Play/PlayPresentationFlow.cs:295` | unplaced |
| `g6-logoff-confirm` | 3 | `src/Lifestone.Client/Play/EndSessionKey.cs:18` | unplaced |
| `gear-keep-needs-search` | 4 | `src/Lifestone.Client/Options/OptionCatalog.Autopilot.cs:68` | unplaced |
| `interiors` | 1 | `src/Lifestone.Client/Interiors/CellStaticLighting.cs:91` | unplaced |
| `interiors-light-reach` | 4 | `src/Lifestone.Client/Interiors/CellObjectLighting.cs:21` | M7 |
| `k4-heal-station-offline` | 1 | `tests/Lifestone.Client.Tests/Session/Casting/CastAdoptionTests.cs:17` | unplaced |
| `lead` | 1 | `src/Lifestone.Client/LegalNotices.cs:23` | unplaced |
| `login-burst-frame` | 20 | `src/Lifestone.Client/Session/GameSession.cs:228` | unplaced |
| `m3-attackable-rule` | 5 | `src/Lifestone.Client/Play/AutoTargetTriggers.cs:17` | unplaced |
| `m3-autotarget-attacker-flag` | 3 | `src/Lifestone.Client/Play/AutoTargetTriggers.cs:16` | unplaced |
| `m3-combat-mode-selection` | 1 | `tests/Lifestone.Client.Tests/Play/AutoTargetTriggersTests.cs:240` | unplaced |
| `m3-environs-fog` | 8 | `src/Lifestone.Client/Audio/AmbientEnvirons.cs:19` | M7 |
| `m3-inventory-delete-alone` | 1 | `tests/Lifestone.Client.Tests/Session/LoginCompleteWaitTests.cs:240` | unplaced |
| `m3-standin-human-look` | 7 | `src/Lifestone.Client/Play/OfflinePlayerLook.cs:44` | unplaced |
| `m3-standin-pack-wire` | 1 | `tests/Lifestone.Client.Tests/Session/StandInInventoryTests.cs:12` | unplaced |
| `m3-standin-weenies` | 14 | `src/Lifestone.Client/Play/LookShotsPlan.cs:83` | unplaced |
| `m4-appraise-section-unknown-flag` | 4 | `src/Lifestone.Net/Messages/Inventory/AppraiseCodecs.cs:8` | unplaced |
| `m4-headless-digest` | 2 | `src/Lifestone.Client/Session/Recording/SessionReplayer.cs:297` | m6-plan-history.md (named) |
| `m4-look-kind-unknown` | 2 | `src/Lifestone.Client/Play/LookShotsPlan.cs:455` | M7 |
| `m4-replay-vitae-digest` | 9 | `src/Lifestone.Client/Session/GameSession.cs:571` | unplaced |
| `m4-shortcut-spell` | 1 | `tests/Lifestone.Client.Tests/Session/ShortcutActionTests.cs:287` | unplaced |
| `m4-vendor-approach` | 13 | `src/Lifestone.Client/Options/OptionCatalog.Hunt.cs:24` | item 1 |
| `m4-vendor-old-pwd` | 2 | `src/Lifestone.Net/Messages/Vendor/VendorCodecs.cs:127` | m6-plan-history.md (named) |
| `m5-6-zero-messages` | 1 | `tests/Lifestone.Client.Tests/Session/ReplayTests.cs:318` | M7 |
| `m5-create-forced` | 4 | `src/Lifestone.Client/Physics/ServerObjectPhysicsHost.cs:42` | M7 |
| `m5-mage-level-credits` | 8 | `src/Lifestone.Client/Options/OptionCatalog.Headless.cs:16` | item 1 |
| `m5-object-cull-cells` | 6 | `src/Lifestone.Client/Session/Recording/SessionReplayer.cs:135` | M7 |
| `m5-object-pk-status` | 3 | `src/Lifestone.Client/Physics/ServerObjectPhysicsHost.cs:110` | m6-plan-history.md (named) |
| `m5-reenter-forced` | 4 | `src/Lifestone.Client/Physics/ServerObjectPhysicsHost.cs:49` | M7 |
| `m6-bank-kit-file` | 1 | `src/Lifestone.Headless/Program.cs:742` | unplaced |
| `m6-climber-creation-credits` | 7 | `src/Lifestone.Client/Options/OptionCatalog.Headless.cs:11` | m6-plan-history.md (named) |
| `m6-climber-no-grant` | 5 | `src/Lifestone.Client/Options/OptionCatalog.Session.cs:20` | m6-plan-history.md (named) |
| `m6-creature-health` | 15 | `src/Lifestone.Client/Session/Bestiary/KindNumbers.cs:42` | unplaced |
| `m6-quest-timers-no-store` | 9 | `src/Lifestone.Client/Session/Hosting/HeadlessAutopilotScenario.cs:39` | m6-plan-history.md (named) |
| `m6-shot-arc-start` | 1 | `src/Lifestone.Client/Session/Casting/ShotCheck.cs:76` | unplaced |
| `m6-shot-no-setup` | 3 | `src/Lifestone.Client/Session/Casting/ShotCheck.cs:197` | unplaced |
| `m6-sticky-walk-back` | 7 | `src/Lifestone.Client/Session/Casting/ShotCheck.cs:422` | unplaced |
| `net` | 10 | `src/Lifestone.Client/Session/SessionJitWarmUp.cs:54` | unplaced |
| `objects` | 7 | `src/Lifestone.Client/Objects/LandblockObjectLod.cs:49` | M7 |
| `outfit-armour-needs-search` | 3 | `src/Lifestone.Client/Options/OptionCatalog.Autopilot.cs:70` | unplaced |
| `outfit-field-needs-search` | 3 | `src/Lifestone.Client/Options/OptionCatalog.Autopilot.cs:67` | unplaced |
| `outfit-outdoor-needs-score` | 4 | `src/Lifestone.Client/Options/OptionCatalog.Autopilot.cs:69` | unplaced |
| `outfit-search-needs-score` | 4 | `src/Lifestone.Client/Options/OptionCatalog.Autopilot.cs:66` | unplaced |
| `portal` | 15 | `src/Lifestone.Client/PortalSpace/PortalSessionBridge.cs:87` | unplaced |
| `portal-logoff-hold` | 3 | `src/Lifestone.Client/PortalSpace/PortalSpaceDirector.cs:144` | unplaced |
| `race-busy-hands-no-components` | 1 | `src/Lifestone.Client/Session/SpellTableHost.cs:69` | unplaced |
| `record-audio-check` | 2 | `src/Lifestone.Client/Audio/WaveLevels.cs:27` | unplaced |
| `replay-tick-boundary` | 1 | `src/Lifestone.Client/Session/Recording/SessionReplayer.cs:130` | unplaced |
| `route-buildings` | 1 | `src/Lifestone.WorldWalk/SpotRouteRun.cs:98` | unplaced |
| `route-events` | 1 | `src/Lifestone.WorldWalk/SpotRouteRun.cs:77` | unplaced |
| `route-long-walk` | 1 | `src/Lifestone.WorldWalk/SpotRouteRun.cs:525` | unplaced |
| `route-no-map` | 1 | `src/Lifestone.WorldWalk/SpotRouteRun.cs:252` | unplaced |
| `route-summoned` | 1 | `src/Lifestone.WorldWalk/SpotRouteRun.cs:159` | unplaced |
| `route-travel-file` | 1 | `src/Lifestone.WorldWalk/SpotRouteRun.cs:447` | unplaced |
| `route-travel-goal` | 1 | `src/Lifestone.WorldWalk/SpotRouteRun.cs:482` | unplaced |
| `route-travel-start` | 1 | `src/Lifestone.WorldWalk/SpotRouteRun.cs:466` | unplaced |
| `s05-turbine-queue` | 1 | `src/Lifestone.Net/Session/SessionMachine.World.cs:973` | unplaced |
| `st16-exit-quest` | 1 | `tests/Lifestone.Client.Tests/Session/AcademyExitScenarioTests.cs:267` | m6-plan-history.md (named) |
| `state-carry-augmentation` | 3 | `src/Lifestone.Client/Session/QualitiesWeenie.cs:37` | unplaced |
| `state-enchantments` | 2 | `src/Lifestone.Client/Session/QualitiesWeenie.cs:53` | unplaced |
| `state-enlightenment` | 1 | `src/Lifestone.Client/Session/QualitiesWeenie.cs:53` | unplaced |
| `state-pk-status` | 4 | `src/Lifestone.Client/Session/QualitiesWeenie.cs:60` | unplaced |
| `thinking-long-job` | 2 | `src/Lifestone.Client/Scheduling/ThinkingThread.cs:31` | unplaced |
| `video-camera` | 1 | `src/Lifestone.Client/Camera/ChaseCameraModel.cs:343` | m6-plan-history.md (named) |
| `villa-house-portal-walk` | 6 | `src/Lifestone.Client/Options/OptionCatalog.Autopilot.cs:34` | unplaced |

### Quests and errands (33 names)

| TODO name | Tags | First place | Placed by the plan |
|---|---|---|---|
| `m5-6-headless-confirm-reply` | 2 | `src/Lifestone.Client/Session/Quests/QuestConfirmRule.cs:38` | item 5 |
| `m6-academy-courtyard-arrival` | 1 | `tests/Lifestone.Client.Tests/Session/Quests/QuestProfileTests.cs:72` | m6-plan-history.md (named) |
| `m6-academy-hive-orb` | 1 | `tests/Lifestone.Client.Tests/Session/Quests/QuestProfileTests.cs:74` | m6-plan-history.md (named) |
| `m6-academy-hive-ramp` | 4 | `src/Lifestone.Client/Session/Quests/quests/academy.json:626` | m6-plan-history.md (named) |
| `m6-academy-outer-courtyard` | 1 | `tests/Lifestone.Client.Tests/Session/Quests/QuestProfileTests.cs:72` | m6-plan-history.md (named) |
| `m6-academy-sentry-ramp` | 5 | `src/Lifestone.Client/Session/Quests/quests/academy.json:626` | m6-plan-history.md (named) |
| `m6-academy-spawns` | 1 | `tests/Lifestone.Client.Tests/Session/Quests/QuestProfileTests.cs:74` | m6-plan-history.md (named) |
| `m6-academy-token-kill` | 1 | `tests/Lifestone.Client.Tests/Session/Quests/QuestProfileTests.cs:74` | m6-plan-history.md (named) |
| `m6-alabree-entry-walk` | 3 | `src/Lifestone.Client/Session/Quests/quests/blood-shreth-kill-task.json:149` | m6-plan-history.md (named) |
| `m6-armour-bot-off` | 3 | `src/Lifestone.Client/Session/Quests/quests/pathwarden.json:111` | unplaced |
| `m6-burun-surface-walk` | 3 | `src/Lifestone.Client/Session/Quests/quests/burun-history.json:38` | unplaced |
| `m6-cmd-quest-sellfirst` | 4 | `src/Lifestone.Client/Session/Autopilot/AutopilotScenario.Errand.cs:213` | unplaced |
| `m6-create-list-general-read` | 7 | `src/Lifestone.Client/Session/Quests/Quest.cs:277` | unplaced |
| `m6-fetch-hive-drop` | 7 | `src/Lifestone.Client/Session/Quests/quests/four-stones-of-jojii.json:130` | unplaced |
| `m6-hunt-stock-no-line` | 1 | `src/Lifestone.Client/Session/Autopilot/AutopilotScenario.ErrandStock.cs:188` | unplaced |
| `m6-hunt-stock-unread` | 2 | `src/Lifestone.Client/Session/Autopilot/AutopilotScenario.ErrandStock.cs:36` | unplaced |
| `m6-ladder-errand-missed` | 5 | `src/Lifestone.Client/Session/Autopilot/AutopilotQuestRule.cs:58` | unplaced |
| `m6-offline-fetch-walks` | 10 | `src/Lifestone.Client/Session/Quests/quests/repaired-shadow-stone.json:88` | unplaced |
| `m6-pathwarden-quest-row` | 1 | `src/Lifestone.Client/Session/Quests/quests/pathwarden.json:92` | unplaced |
| `m6-probe-start-surface` | 2 | `src/Lifestone.Client/Session/Quests/quests/academy-skip.json:113` | m6-plan-history.md (named) |
| `m6-quest-stamp-time` | 1 | `src/Lifestone.Client/Session/Quests/QuestTimers.cs:37` | m6-plan-history.md (named) |
| `m6-quest-timers-unowned` | 4 | `src/Lifestone.Client/Session/Quests/QuestTimers.cs:18` | m6-plan-history.md (named) |
| `m6-repository-cliff-climb` | 2 | `src/Lifestone.Client/Session/Quests/quests/repaired-shadow-stone.json:38` | unplaced |
| `m6-roll-under-plan` | 3 | `src/Lifestone.Client/Session/Quests/RecipeSkillPlan.cs:64` | unplaced |
| `m6-starter-burden` | 1 | `src/Lifestone.Client/Session/Quests/quests/pathwarden.json:91` | m6-plan-history.md (named) |
| `m6-xarabydun-route` | 1 | `src/Lifestone.Client/Session/Quests/quests/repaired-shadow-stone.json:200` | unplaced |
| `m6-yanshi-route` | 3 | `src/Lifestone.Client/Session/Quests/quests/burun-history.json:331` | unplaced |
| `m7-s5-errand-results-unread` | 4 | `src/Lifestone.Client/Session/Autopilot/AutopilotScenario.Errand.cs:405` | unplaced |
| `m7-s5-errand-unmapped` | 3 | `src/Lifestone.Client/Session/Autopilot/AutopilotScenario.Errand.cs:390` | unplaced |
| `m7-s5-errand-warnings-unread` | 2 | `src/Lifestone.Client/Session/Autopilot/AutopilotScenario.Errand.cs:426` | unplaced |
| `name` | 7 | `src/Lifestone.Client/Session/Autopilot/Instructions/Errand.cs:51` | unplaced |
| `quest-hold-xptable` | 2 | `src/Lifestone.Client/Session/Quests/Quest.cs:559` | unplaced |
| `st16-quest-restore` | 8 | `src/Lifestone.Client/Session/Scenarios/RoutePlay.Quest.cs:284` | m6-plan-history.md (named) |

### Rating and simulator (54 names)

| TODO name | Tags | First place | Placed by the plan |
|---|---|---|---|
| `bestiary-arms-sets` | 1 | `tools/fight-sim/BestiaryArms.cs:413` | unplaced |
| `dungeon-fit-build-components` | 2 | `tools/fight-sim/Build.cs:135` | unplaced |
| `dungeon-fit-build-item-buffs` | 2 | `tools/fight-sim/Build.cs:136` | unplaced |
| `dungeon-fit-build-load` | 1 | `tools/fight-sim/Build.cs:52` | unplaced |
| `fight-sim-ace-random` | 2 | `tools/fight-sim/AceRandom.cs:15` | unplaced |
| `fight-sim-finishing-bolt` | 1 | `tools/fight-sim/InFight.cs:396` | unplaced |
| `fight-sim-heartbeat` | 3 | `tools/fight-sim/Blows.cs:146` | unplaced |
| `fight-sim-missile-kit` | 1 | `tools/fight-sim/Blows.cs:283` | unplaced |
| `fight-sim-multi-projectile` | 3 | `tools/fight-sim/InFight.cs:401` | unplaced |
| `fight-sim-no-capped-bolt` | 1 | `tools/fight-sim/Commands.cs:389` | unplaced |
| `fight-sim-no-health` | 1 | `tools/fight-sim/Kills.cs:87` | unplaced |
| `fight-sim-no-maneuver` | 1 | `tools/fight-sim/Blows.cs:317` | unplaced |
| `fight-sim-opener-rules` | 1 | `tools/fight-sim/OpenerPick.cs:319` | unplaced |
| `fight-sim-quests` | 1 | `tools/fight-sim/World.cs:297` | unplaced |
| `fight-sim-rank-cattle` | 1 | `tools/fight-sim/Census.cs:69` | unplaced |
| `fight-sim-rank-her-drift` | 2 | `tools/fight-sim/Kills.cs:58` | unplaced |
| `fight-sim-restore-differs` | 1 | `tools/fight-sim/Kills.cs:68` | unplaced |
| `fight-sim-spell-missing` | 1 | `tools/fight-sim/Blows.cs:412` | unplaced |
| `fight-sim-spell-projectile` | 1 | `tools/fight-sim/Blows.cs:422` | unplaced |
| `fight-sim-volley-geometry` | 2 | `src/Lifestone.Client/Session/Rating/Incoming.cs:546` | unplaced |
| `m6-dealt-nearest-of-name` | 1 | `tools/fight-sim/RateCheckLive.cs:254` | unplaced |
| `maps-no-setup` | 3 | `src/Lifestone.Client/Session/Rating/Play/RatedGroundMaps.cs:155` | unplaced |
| `outfit-item-spell-values` | 1 | `src/Lifestone.Client/Session/Rating/OutfitSheet.cs:15` | unplaced |
| `outfit-spell-unread` | 1 | `src/Lifestone.Client/Session/Rating/OutfitSheet.cs:13` | unplaced |
| `rating-armour-unread` | 1 | `src/Lifestone.Client/Session/Rating/HerSheetLive.cs:13` | unplaced |
| `rating-calibrate-zero-incoming` | 1 | `src/Lifestone.Client/Session/Rating/Calibration.cs:118` | unplaced |
| `rating-cast-seconds` | 1 | `src/Lifestone.Client/Session/Rating/HerSheet.cs:127` | unplaced |
| `rating-caster-crit` | 1 | `src/Lifestone.Client/Session/Rating/HerSheet.cs:219` | unplaced |
| `rating-drain-heals` | 1 | `src/Lifestone.Client/Session/Rating/HerSheet.cs:130` | unplaced |
| `rating-emergency-cast-seconds` | 1 | `src/Lifestone.Client/Session/Rating/HealedFight.cs:494` | unplaced |
| `rating-ignore-magic-armour` | 2 | `src/Lifestone.Client/Session/Rating/Incoming.cs:555` | unplaced |
| `rating-kind-defence` | 1 | `src/Lifestone.Client/Session/Rating/KindRating.cs:52` | unplaced |
| `rating-live-jump` | 1 | `src/Lifestone.Client/Session/Rating/Play/GroundPick.cs:72` | unplaced |
| `rating-live-quests` | 1 | `src/Lifestone.Client/Session/Rating/Play/GroundPick.cs:69` | unplaced |
| `rating-loop-seconds` | 1 | `src/Lifestone.Client/Session/Rating/HerSheet.cs:133` | unplaced |
| `rating-mana-drinks` | 1 | `src/Lifestone.Client/Session/Rating/HerSheet.cs:136` | unplaced |
| `rating-map-build` | 1 | `src/Lifestone.Client/Session/Rating/Play/RatedGroundMaps.cs:142` | unplaced |
| `rating-map-no-slots` | 1 | `src/Lifestone.Client/Session/Rating/Play/RatedGroundMaps.cs:57` | unplaced |
| `rating-map-objects` | 1 | `src/Lifestone.Client/Session/Rating/Play/RatedGroundMaps.cs:46` | unplaced |
| `rating-map-slot-points` | 1 | `src/Lifestone.Client/Session/Rating/Play/RatedGroundMaps.cs:43` | unplaced |
| `rating-natural-resist-split` | 1 | `src/Lifestone.Client/Session/Rating/HerSheet.cs:139` | unplaced |
| `rating-no-bolt` | 1 | `src/Lifestone.Client/Session/Rating/KindRating.cs:54` | unplaced |
| `rating-opener-seconds` | 1 | `tools/fight-sim/RateCheckLive.cs:224` | unplaced |
| `rating-outdoor-ground` | 3 | `src/Lifestone.Client/Session/Rating/Play/RatedGroundMaps.cs:48` | unplaced |
| `rating-pick-lapsed-buff` | 1 | `src/Lifestone.Client/Session/Rating/Play/RatedSwitch.cs:51` | unplaced |
| `rating-play-job` | 1 | `src/Lifestone.Client/Session/Rating/Play/RatingPlay.cs:195` | unplaced |
| `rating-server-xp-modifier` | 1 | `src/Lifestone.Client/Session/Rating/HerSheetLive.cs:15` | unplaced |
| `rating-session-entry` | 1 | `src/Lifestone.Client/Session/Rating/SessionStart.cs:19` | unplaced |
| `rating-session-low-bar` | 1 | `src/Lifestone.Client/Session/Rating/SessionStart.cs:16` | unplaced |
| `rating-sheet-no-save` | 1 | `src/Lifestone.Client/Session/Rating/HerSheetFile.cs:18` | unplaced |
| `rating-target-enchantments` | 1 | `src/Lifestone.Client/Session/Rating/KindRating.cs:57` | unplaced |
| `rating-untyped-damage` | 2 | `src/Lifestone.Client/Session/Rating/Incoming.cs:621` | unplaced |
| `rating-upkeep-items-live` | 1 | `src/Lifestone.Client/Session/Rating/HerSheetLive.cs:97` | unplaced |
| `rating-volley-rows` | 1 | `src/Lifestone.Client/Session/Rating/Incoming.cs:547` | unplaced |

### Server and backend (7 names)

| TODO name | Tags | First place | Placed by the plan |
|---|---|---|---|
| `chess-exit-delay` | 2 | `server/mod/Lifestone.ServerMod/Core/ChessEndRules.cs:26` | unplaced |
| `item-creature` | 4 | `server/mod/Lifestone.ServerMod/Verbs/ItemVerb.cs:28` | unplaced |
| `m6-buffbot-dance` | 2 | `server/mod/Lifestone.ServerMod/BuffBotBody.cs:399` | unplaced |
| `m6-buffbot-hook` | 1 | `server/mod/Lifestone.ServerMod/BuffBotBody.cs:134` | unplaced |
| `m6-buffbot-profiles` | 5 | `server/mod/Shared/BuffBotWire.cs:34` | m6-plan-history.md (named) |
| `m6-buffbot-spell` | 1 | `server/mod/Lifestone.ServerMod/BuffBotBody.cs:290` | unplaced |
| `m6-buffbot-step` | 1 | `server/mod/Lifestone.ServerMod/BuffBot.cs:342` | unplaced |

### Session core (actions, state, wire) (73 names)

| TODO name | Tags | First place | Placed by the plan |
|---|---|---|---|
| `chess-join-unanswered` | 3 | `src/Lifestone.Client/Session/Actions/Trackers/ChessTrackers.cs:11` | unplaced |
| `combat-mode-guard-problem` | 5 | `src/Lifestone.Client/Session/Contracts/CombatModeGuard.cs:182` | item 1 |
| `friends-update-type` | 2 | `src/Lifestone.Client/Session/State/GameStateReducer.Fellowship.cs:203` | unplaced |
| `g4-enchantment-affects-skills` | 3 | `src/Lifestone.Client/Session/Contracts/EnchantmentRules.cs:192` | unplaced |
| `g4-quality-filter` | 8 | `src/Lifestone.Client/Session/Contracts/EnchantmentRules.cs:18` | unplaced |
| `g4-quality-filter-install` | 1 | `src/Lifestone.Client/Session/Contracts/EnchantmentRules.cs:21` | unplaced |
| `g6-options-save` | 1 | `src/Lifestone.Client/Session/State/SessionNotices.cs:38` | unplaced |
| `loopback-start-frame` | 2 | `tests/Lifestone.Loopback.Tests/Net/LivePlacement.cs:38` | m6-plan-history.md (named) |
| `m3-burden-capacity` | 1 | `src/Lifestone.Client/Session/Contracts/PlayerInventory.cs:61` | unplaced |
| `m3-cast-no-spell-table` | 8 | `src/Lifestone.Client/Session/Actions/ActionApi.cs:365` | unplaced |
| `m3-cast-other-target-proof` | 11 | `src/Lifestone.Client/Session/Actions/Trackers/MagicTrackers.cs:32` | M7 |
| `m3-cast-projectile-attribution` | 11 | `src/Lifestone.Client/Session/Actions/ActionApi.cs:374` | item 3 (M6 3 doc, §9 "New in item 3": `f10-target-attributes |
| `m3-enchant-bucket` | 4 | `src/Lifestone.Client/Session/Contracts/EnchantmentRules.cs:253` | unplaced |
| `m3-enchant-expiry-name` | 3 | `src/Lifestone.Client/Session/State/GameStateReducer.Enchantments.cs:22` | unplaced |
| `m3-enchant-overdue` | 10 | `src/Lifestone.Client/Session/Contracts/EnchantmentRules.cs:70` | unplaced |
| `m3-enchant-qualities-event` | 1 | `src/Lifestone.Client/Session/State/GameStateReducer.Enchantments.cs:23` | unplaced |
| `m3-enchant-type-parity` | 3 | `src/Lifestone.Client/Session/Contracts/EnchantmentRules.cs:252` | unplaced |
| `m3-inventory-delete-retail` | 2 | `src/Lifestone.Client/Session/State/GameStateReducer.Inventory.cs:524` | unplaced |
| `m3-inventory-foci` | 1 | `src/Lifestone.Client/Session/State/GameStateReducer.Inventory.cs:583` | unplaced |
| `m3-pickup` | 5 | `src/Lifestone.Client/Session/Actions/ActionApi.cs:1012` | unplaced |
| `m3-purge-empty` | 3 | `src/Lifestone.Client/Session/State/GameStateReducer.Enchantments.cs:306` | unplaced |
| `m3-skill-aug-bonus` | 1 | `src/Lifestone.Client/Session/Contracts/SkillRules.cs:21` | unplaced |
| `m3-squelch-combat` | 2 | `src/Lifestone.Client/Session/Actions/Trackers/CombatTrackers.cs:150` | M7 |
| `m3-weenie-error-text` | 7 | `src/Lifestone.Client/Session/Contracts/WeenieErrorText.cs:16` | unplaced |
| `m3-weenie-error-type` | 3 | `src/Lifestone.Client/Session/Contracts/WeenieErrorText.cs:16` | unplaced |
| `m3-wield-second-choice` | 1 | `src/Lifestone.Client/Session/Contracts/WieldSlotChoice.cs:10` | unplaced |
| `m4-appraise-fail-live` | 4 | `src/Lifestone.Client/Session/Actions/ActionPolicy.cs:287` | item 2 |
| `m4-attack-done-event` | 4 | `src/Lifestone.Client/Session/State/GameStateReducer.Combat.cs:88` | unplaced |
| `m4-attack-done-retail-cite` | 2 | `src/Lifestone.Client/Session/Contracts/AttackSequence.cs:28` | unplaced |
| `m4-attack-wire-ctor` | 1 | `src/Lifestone.Client/Session/State/GameStateReducer.cs:63` | unplaced |
| `m4-buy-trailer` | 2 | `src/Lifestone.Client/Session/Actions/Trackers/VendorTrackers.cs:421` | unplaced |
| `m4-creature-level` | 5 | `src/Lifestone.Client/Session/Contracts/WorldObjectTable.cs:317` | item 0's sweep |
| `m4-gear-mana` | 22 | `src/Lifestone.Client/Session/Actions/Trackers/ManaStoneTracker.cs:9` | unplaced |
| `m4-give-chain` | 6 | `src/Lifestone.Client/Session/Actions/ActionApi.cs:1924` | item 5 |
| `m4-heal-full-vital-live` | 9 | `src/Lifestone.Client/Session/Actions/Trackers/HealTrackers.cs:16` | M7 |
| `m4-heal-other-target` | 1 | `src/Lifestone.Client/Session/Contracts/HealResult.cs:24` | M7 |
| `m4-heal-ready-stance` | 1 | `src/Lifestone.Client/Session/Actions/Trackers/HealTrackers.cs:120` | M7 |
| `m4-item-move-retail-cites` | 8 | `src/Lifestone.Client/Session/Actions/Trackers/ItemMoveTrackers.cs:278` | M7 |
| `m4-last-arrow-launch` | 7 | `src/Lifestone.Client/Session/Actions/Trackers/CombatTrackers.cs:219` | M7 |
| `m4-missile-transient-text` | 3 | `src/Lifestone.Client/Session/Actions/Trackers/CombatTrackers.cs:219` | M7 |
| `m4-pickup-merge` | 1 | `src/Lifestone.Client/Session/Actions/Trackers/ItemMoveTrackers.cs:185` | item 2 |
| `m4-retail-handler-00c9` | 1 | `src/Lifestone.Client/Session/State/GameStateReducer.Appraisal.cs:17` | M7 |
| `m4-retail-handler-0196` | 4 | `src/Lifestone.Client/Session/Actions/Trackers/ContainerTrackers.cs:14` | M7 |
| `m4-retail-vendor-price` | 1 | `src/Lifestone.Client/Session/Contracts/VendorStock.cs:80` | M7 |
| `m4-retail-wield-stance` | 1 | `src/Lifestone.Client/Session/Contracts/CombatStances.cs:21` | M7 |
| `m4-shortcut-classify` | 2 | `src/Lifestone.Client/Session/Actions/ShortcutActions.cs:13` | unplaced |
| `m4-shortcut-eligible-flags` | 5 | `src/Lifestone.Client/Session/Actions/ActionApi.cs:3035` | unplaced |
| `m4-shortcut-missing-at-login` | 3 | `src/Lifestone.Client/Session/Contracts/ShortcutBar.cs:66` | unplaced |
| `m4-standin-combat-style` | 4 | `src/Lifestone.Client/Session/Contracts/CombatStances.cs:2` | unplaced |
| `m4-vendor-issellable-wire` | 3 | `src/Lifestone.Client/Session/Contracts/VendorStock.cs:234` | item 2 |
| `m5-6-property-unknown-object` | 3 | `src/Lifestone.Client/Session/State/GameStateReducer.Properties.cs:21` | M7 |
| `m5-6-public-update-handler` | 1 | `src/Lifestone.Client/Session/State/GameStateReducer.Properties.cs:19` | M7 |
| `m5-6-quality-stamp-tags` | 1 | `src/Lifestone.Client/Session/State/GameStateReducer.Properties.cs:30` | M7 |
| `m5-6-recall-anim-length` | 4 | `src/Lifestone.Client/Session/Actions/Trackers/RetailTrancheTrackers.cs:197` | item 4 |
| `m5-dequip-fallback-full` | 1 | `src/Lifestone.Client/Session/State/GameStateReducer.Inventory.cs:418` | item 2 |
| `m5-options-block-flags` | 1 | `src/Lifestone.Net/Messages/Actions/MagicActionCodecs.cs:228` | M7 |
| `m5-options-block-genericqualities` | 1 | `src/Lifestone.Net/Messages/Actions/MagicActionCodecs.cs:226` | unplaced |
| `m6-15-bars-unread` | 3 | `src/Lifestone.Client/Session/Actions/PlayerRulesGate.cs:22` | unplaced |
| `m6-15-spell-undescribed` | 1 | `src/Lifestone.Client/Session/Actions/PlayerRulesGate.cs:120` | unplaced |
| `m6-cast-hands-no-dats` | 4 | `src/Lifestone.Client/Session/Actions/ActionApi.cs:390` | unplaced |
| `m6-loot-open-pickup-length` | 3 | `src/Lifestone.Client/Session/Actions/ActionApi.UseBusy.cs:65` | unplaced |
| `m6-sticky-position` | 7 | `src/Lifestone.Client/Session/Contracts/LivePositions.cs:78` | unplaced |
| `quest-display-contract` | 3 | `src/Lifestone.Client/Session/State/GameStateReducer.Contracts.cs:20` | unplaced |
| `race-busy-hands-unknown` | 5 | `src/Lifestone.Client/Session/Actions/ActionApi.cs:463` | unplaced |
| `retail-handler-0023` | 3 | `src/Lifestone.Client/Session/State/GameStateReducer.Inventory.cs:22` | unplaced |
| `retail-handler-0024` | 3 | `src/Lifestone.Client/Session/State/GameStateReducer.Inventory.cs:22` | unplaced |
| `s05-turbine-blob-size` | 2 | `src/Lifestone.Client/Session/Actions/Trackers/ChatChannelTrackers.cs:89` | unplaced |
| `state` | 33 | `src/Lifestone.Client/Session/Actions/ActionApi.cs:1834` | unplaced |
| `trade-unknown-side` | 1 | `src/Lifestone.Client/Session/State/GameStateReducer.Trade.cs:70` | unplaced |
| `villa-house-profile-flags` | 1 | `src/Lifestone.Client/Session/State/GameStateReducer.House.cs:51` | unplaced |
| `villa-house-status-text` | 2 | `src/Lifestone.Client/Session/State/GameStateReducer.House.cs:95` | unplaced |
| `villa-retail-house-senders` | 1 | `src/Lifestone.Net/Messages/Actions/HouseActionCodecs.cs:19` | unplaced |
| `villa-unsent-house-events` | 2 | `src/Lifestone.Client/Session/State/GameStateReducer.House.cs:14` | unplaced |

### Sprint and climb (316 names)

| TODO name | Tags | First place | Placed by the plan |
|---|---|---|---|
| `auto-ground-approach` | 9 | `src/Lifestone.Client/Session/Grounds/AutoGround.cs:1263` | unplaced |
| `auto-ground-approach-dungeon` | 2 | `src/Lifestone.Client/Session/Grounds/AutoGround.cs:1883` | unplaced |
| `auto-ground-attack-facts` | 2 | `src/Lifestone.Client/Session/Grounds/AutoGround.cs:799` | unplaced |
| `auto-ground-body-run` | 17 | `src/Lifestone.Client/Session/Grounds/AutoGround.cs:352` | unplaced |
| `auto-ground-crossing-pack` | 5 | `src/Lifestone.Client/Session/Grounds/AutoGround.cs:1584` | unplaced |
| `auto-ground-door-extent` | 2 | `src/Lifestone.Client/Session/Grounds/AutoGround.cs:661` | unplaced |
| `auto-ground-entry` | 2 | `src/Lifestone.Client/Session/Grounds/AutoGround.cs:286` | unplaced |
| `auto-ground-entry-front` | 4 | `src/Lifestone.Client/Session/Grounds/AutoGround.cs:1383` | unplaced |
| `auto-ground-entry-off-the-land` | 5 | `src/Lifestone.Client/Session/Grounds/AutoGround.cs:1476` | unplaced |
| `auto-ground-galleries` | 3 | `src/Lifestone.Client/Session/Grounds/AutoGround.cs:272` | unplaced |
| `auto-ground-hazard-shape` | 1 | `src/Lifestone.Client/Session/Grounds/AutoGround.cs:516` | unplaced |
| `auto-ground-hazards` | 2 | `src/Lifestone.Client/Session/Grounds/AutoGround.cs:505` | unplaced |
| `auto-ground-kit` | 6 | `src/Lifestone.Client/Session/Grounds/AutoGround.cs:823` | unplaced |
| `auto-ground-kit-bot` | 1 | `src/Lifestone.Client/Session/Grounds/AutoGround.cs:1007` | unplaced |
| `auto-ground-kit-counts` | 1 | `src/Lifestone.Client/Session/Grounds/AutoGround.cs:1032` | unplaced |
| `auto-ground-kit-cut-over` | 1 | `src/Lifestone.Client/Session/Grounds/AutoGround.cs:1008` | unplaced |
| `auto-ground-kit-element` | 1 | `src/Lifestone.Client/Session/Grounds/AutoGround.cs:979` | unplaced |
| `auto-ground-kit-other-casts` | 2 | `src/Lifestone.Client/Session/Grounds/AutoKit.cs:92` | unplaced |
| `auto-ground-kit-tour-rate` | 1 | `src/Lifestone.Client/Session/Grounds/AutoGround.cs:1011` | unplaced |
| `auto-ground-leg-packs` | 1 | `src/Lifestone.Client/Session/Grounds/AutoGround.cs:332` | unplaced |
| `auto-ground-levers` | 3 | `src/Lifestone.Client/Session/Grounds/AutoGround.cs:574` | unplaced |
| `auto-ground-locked-door-way` | 1 | `src/Lifestone.Client/Session/Grounds/AutoGround.cs:684` | unplaced |
| `auto-ground-name` | 1 | `src/Lifestone.Client/Session/Grounds/AutoGround.cs:241` | unplaced |
| `auto-ground-no-target` | 2 | `src/Lifestone.Client/Session/Grounds/AutoGround.cs:281` | unplaced |
| `auto-ground-pack-cut` | 1 | `src/Lifestone.Client/Session/Grounds/AutoGround.cs:328` | unplaced |
| `auto-ground-plate-crossing` | 3 | `src/Lifestone.Client/Session/Grounds/GeneratedGrounds.cs:399` | unplaced |
| `auto-ground-plates` | 12 | `src/Lifestone.Client/Session/Grounds/AutoGround.cs:419` | unplaced |
| `auto-ground-plates-kinds` | 2 | `src/Lifestone.Client/Session/Grounds/AutoGround.cs:426` | unplaced |
| `auto-ground-plates-scale` | 1 | `src/Lifestone.Client/Session/Grounds/AutoGround.cs:439` | unplaced |
| `auto-ground-recall-ready` | 2 | `src/Lifestone.Client/Session/Grounds/AutoGround.cs:1313` | unplaced |
| `auto-ground-spot` | 2 | `src/Lifestone.Client/Session/Grounds/AutoGround.cs:1087` | unplaced |
| `auto-ground-spot-cell` | 2 | `src/Lifestone.Client/Session/Grounds/AutoGround.cs:1118` | unplaced |
| `auto-ground-walked-crossings` | 1 | `src/Lifestone.Client/Session/Grounds/AutoGround.cs:266` | unplaced |
| `auto-ground-way-home` | 2 | `src/Lifestone.Client/Session/Grounds/AutoGround.cs:1317` | unplaced |
| `auto-ground-way-in` | 14 | `src/Lifestone.Client/Session/Grounds/AutoGround.cs:1201` | unplaced |
| `auto-ground-way-in-creatures` | 8 | `src/Lifestone.Client/Session/Grounds/AutoGround.cs:1602` | unplaced |
| `auto-ground-way-in-creatures-unrated` | 2 | `src/Lifestone.Client/Session/Grounds/WayInCreatures.cs:427` | unplaced |
| `auto-ground-way-in-creatures-wide` | 1 | `src/Lifestone.Client/Session/Grounds/WayInCreatures.cs:428` | unplaced |
| `auto-ground-way-in-land` | 4 | `src/Lifestone.Client/Session/Grounds/AutoGround.cs:1601` | unplaced |
| `auto-ground-way-in-spawned` | 2 | `tests/Lifestone.Client.Tests/Session/Grounds/AutoGroundTests.cs:1422` | unplaced |
| `auto-ground-way-in-start` | 2 | `src/Lifestone.Client/Session/Grounds/AutoGround.cs:1272` | unplaced |
| `auto-ground-way-in-tie` | 2 | `src/Lifestone.Client/Session/Grounds/AutoGround.cs:1829` | unplaced |
| `auto-ground-way-in-walk` | 17 | `src/Lifestone.Client/Session/Grounds/GeneratedGrounds.cs:93` | unplaced |
| `auto-place-goal` | 3 | `src/Lifestone.Client/Session/Grounds/AutoPlace.cs:61` | unplaced |
| `auto-place-inner-portal` | 2 | `src/Lifestone.Client/Session/Grounds/AutoPlace.cs:177` | unplaced |
| `auto-place-join` | 4 | `src/Lifestone.Client/Session/Grounds/AutoPlace.cs:251` | unplaced |
| `auto-place-way-home` | 2 | `src/Lifestone.Client/Session/Grounds/AutoPlace.cs:288` | unplaced |
| `dora-academy-exit` | 1 | `src/Lifestone.Client/Session/Scenarios/DoraBuild.cs:1092` | unplaced |
| `dora-build-knows` | 1 | `src/Lifestone.Client/Session/Scenarios/DoraBuild.cs:532` | unplaced |
| `dora-build-stage` | 1 | `src/Lifestone.Client/Session/Scenarios/DoraBuildScenario.cs:338` | unplaced |
| `dora-build-step` | 1 | `src/Lifestone.Client/Session/Scenarios/DoraBuildScenario.cs:534` | unplaced |
| `dora-outfit` | 1 | `src/Lifestone.Client/Session/Scenarios/DoraBuild.cs:878` | unplaced |
| `dungeon-fit-pace-derived` | 2 | `src/Lifestone.Client/Session/Grounds/Maps/SpotTour.cs:22` | unplaced |
| `dungeon-legs-body` | 2 | `src/Lifestone.Client/Session/Grounds/Maps/DungeonLegs.cs:193` | unplaced |
| `engine-climb-replay` | 1 | `tests/Lifestone.Client.Tests/Session/Autopilot/HeadlessClimbTests.cs:25` | unplaced |
| `engine-health-flip` | 7 | `src/Lifestone.Client/Session/Autopilot/AutopilotVitalsGuard.HealthPicture.cs:8` | unplaced |
| `engine-threat-flip` | 6 | `src/Lifestone.Client/Session/Autopilot/AutopilotScenario.ThreatShadow.cs:11` | unplaced |
| `f11-swing-seconds` | 35 | `src/Lifestone.Client/Session/Grounds/GroundDraft.cs:888` | item 3 (M6 3 doc, §9 "New in item 3": `f10-target-attributes |
| `g6-logincheck` | 1 | `src/Lifestone.Client/Session/Scenarios/LoginCheckScenario.cs:403` | m6-plan-history.md (named) |
| `g6-logincheck-sink` | 2 | `src/Lifestone.Client/Session/Scenarios/RoutePlayHost.cs:58` | m6-plan-history.md (named) |
| `ground-draft-arrival` | 6 | `src/Lifestone.Client/Session/Grounds/GroundDraft.cs:490` | unplaced |
| `ground-draft-attributes` | 2 | `src/Lifestone.Client/Session/Grounds/GroundDraft.cs:912` | m6-plan.md section 9 (named) |
| `ground-draft-damage-types` | 2 | `src/Lifestone.Client/Session/Grounds/GroundDraft.cs:946` | m6-plan.md section 9 (named) |
| `ground-draft-delay` | 1 | `src/Lifestone.Client/Session/Grounds/GroundDraft.cs:709` | item 3 (M6 3 doc, §9 "New in item 3": `f10-target-attributes |
| `ground-draft-exit` | 3 | `src/Lifestone.Client/Session/Grounds/GroundDraft.cs:1541` | m6-plan.md section 9 (named) |
| `ground-draft-health` | 2 | `src/Lifestone.Client/Session/Grounds/GroundDraft.cs:926` | m6-plan.md section 9 (named) |
| `ground-draft-home` | 3 | `src/Lifestone.Client/Session/Grounds/GroundDraft.cs:1083` | unplaced |
| `ground-draft-link-generator` | 3 | `tests/Lifestone.Client.Tests/Session/Grounds/DenRoomGraphTests.cs:273` | m6-plan-history.md (named) |
| `ground-draft-link-outside` | 1 | `src/Lifestone.Client/Session/Grounds/GroundDraft.cs:730` | unplaced |
| `ground-draft-link-profile` | 1 | `src/Lifestone.Client/Session/Grounds/GroundDraft.cs:723` | unplaced |
| `ground-draft-magic-defense` | 3 | `src/Lifestone.Client/Session/Grounds/GroundDraft.cs:932` | m6-plan.md section 9 (named) |
| `ground-draft-nested` | 1 | `tests/Lifestone.Client.Tests/Session/Grounds/GroundDraftNestedTests.cs:78` | unplaced |
| `ground-draft-nested-deep` | 2 | `src/Lifestone.Client/Session/Grounds/GroundDraft.cs:616` | unplaced |
| `ground-draft-nested-idle` | 2 | `src/Lifestone.Client/Session/Grounds/GroundDraft.cs:622` | unplaced |
| `ground-draft-nested-pick` | 2 | `src/Lifestone.Client/Session/Grounds/GroundDraft.cs:628` | unplaced |
| `ground-draft-portal` | 2 | `src/Lifestone.Client/Session/Grounds/GroundDraft.cs:1062` | unplaced |
| `ground-draft-scatter` | 4 | `src/Lifestone.Client/Session/Grounds/GroundDraft.cs:52` | unplaced |
| `ground-draft-tick` | 3 | `src/Lifestone.Client/Session/Grounds/AutoGround.cs:366` | unplaced |
| `ground-draft-vendor-price` | 1 | `src/Lifestone.Client/Session/Grounds/GroundDraft.cs:1109` | unplaced |
| `ground-draft-vendors` | 1 | `src/Lifestone.Client/Session/Grounds/GroundDraft.cs:1123` | unplaced |
| `ground-multi-landblock` | 7 | `src/Lifestone.Client/Session/Grounds/GroundRooms.cs:15` | item 3 (M6 3 doc, §9 "New in item 3": `f10-target-attributes |
| `ground-plan-gap` | 8 | `src/Lifestone.Client/Session/Grounds/GroundCatalog.cs:39` | m6-plan-history.md (named) |
| `ground-respawn-unseen` | 4 | `src/Lifestone.Client/Session/Grounds/RespawnSchedule.cs:488` | item 3 (M6 3 doc, §9 "New in item 3": `f10-target-attributes |
| `ground-slot-dead-at-start` | 3 | `src/Lifestone.Client/Session/Grounds/RespawnSchedule.cs:30` | item 3 (M6 3 doc, §9 "New in item 3": `f10-target-attributes |
| `hand-set` | 8 | `src/Lifestone.Client/Session/Grounds/GroundDraft.cs:219` | unplaced |
| `holtburg-ring-stall` | 3 | `src/Lifestone.Client/Session/Scenarios/RoutePlay.Obstacles.cs:18` | unplaced |
| `hud-plain-why` | 7 | `src/Lifestone.Client/Session/Autopilot/AutopilotPlain.cs:171` | unplaced |
| `hunt-crossing-stall` | 2 | `src/Lifestone.Client/Session/Scenarios/HuntFollow.cs:53` | item 4 |
| `jump-live` | 1 | `src/Lifestone.Client/Session/Scenarios/JumpLeg.cs:19` | unplaced |
| `m2-throwaway` | 3 | `src/Lifestone.Client/Session/Scenarios/ThrowawayLegScenario.cs:427` | m6-plan-history.md (named) |
| `m3-bind-approach` | 1 | `src/Lifestone.Client/Session/Scenarios/DeathScenario.cs:875` | unplaced |
| `m3-buff-cast-frame-judge` | 1 | `src/Lifestone.Client/Session/Scenarios/BuffLegVerdict.cs:54` | unplaced |
| `m3-death-leg` | 2 | `tests/Lifestone.Client.Tests/Session/DeathLegRunnerTests.cs:463` | unplaced |
| `m3-fight-walk-audit` | 4 | `src/Lifestone.Client/Session/Scenarios/DeathScenario.cs:253` | unplaced |
| `m3-lifestone-radius` | 3 | `src/Lifestone.Client/Session/Scenarios/DeathScenario.cs:88` | unplaced |
| `m4-archer-retreat` | 1 | `src/Lifestone.Client/Session/Scenarios/HuntScenario.cs:101` | unplaced |
| `m4-corpse-run-range` | 2 | `src/Lifestone.Client/Session/Scenarios/DeathScenario.Corpse.cs:31` | m6-plan-history.md (named) |
| `m4-hunt-bind` | 3 | `src/Lifestone.Client/Session/Scenarios/HuntScenario.cs:862` | unplaced |
| `m4-hunt-follow-collision` | 1 | `src/Lifestone.Client/Session/Scenarios/HuntFollow.cs:225` | M7 |
| `m4-hunt-follow-unplaced` | 1 | `src/Lifestone.Client/Session/Scenarios/HuntScenario.cs:2822` | M7 |
| `m4-hunt-ground-unused` | 2 | `src/Lifestone.Client/Session/Scenarios/HuntScenario.cs:392` | unplaced |
| `m4-lie-down-controller` | 1 | `src/Lifestone.Client/Session/Scenarios/DeathScenario.LieDown.cs:254` | unplaced |
| `m4-missile-clear-line` | 2 | `src/Lifestone.Client/Session/Scenarios/HuntScenario.cs:1557` | unplaced |
| `m4-missile-sight-spot` | 1 | `src/Lifestone.Client/Session/Scenarios/HuntScenario.cs:2455` | m6-plan-history.md (named) |
| `m4-seek-terrain-only` | 4 | `src/Lifestone.Client/Session/Scenarios/HuntScenario.cs:1647` | unplaced |
| `m4-travel-failure-unnamed` | 3 | `src/Lifestone.Client/Session/Scenarios/HuntScenario.cs:2031` | item 4 |
| `m4-travel-no-reason` | 1 | `src/Lifestone.Client/Session/Scenarios/GroundExit.cs:212` | m6-plan-history.md (named) |
| `m5-audit-kit-restock` | 1 | `src/Lifestone.Client/Session/Autopilot/AutopilotScenario.FullAudit.cs:415` | item 6 |
| `m5-autopilot-death-unscripted` | 1 | `tests/Lifestone.Client.Tests/Session/Autopilot/AutopilotTests.cs:301` | m6-plan-history.md (named) |
| `m5-autopilot-test-chat` | 3 | `src/Lifestone.Client/Session/Autopilot/ChatWait.cs:55` | item 6 |
| `m5-autopilot-test-key` | 1 | `src/Lifestone.Client/Session/Autopilot/ControlDrill.cs:565` | item 6 |
| `m5-build-bind-text` | 2 | `src/Lifestone.Client/Session/Scenarios/LifestoneBindLeg.cs:129` | item 0 |
| `m5-death-older-corpse` | 4 | `src/Lifestone.Client/Session/Autopilot/AutopilotScenario.VitaeBurn.cs:87` | item 6 |
| `m5-drain-magic-defence-formula` | 2 | `src/Lifestone.Client/Session/Grounds/profiles/black-spawn-den-aluvian.json:11` | item 1 |
| `m5-logistics-xptable` | 3 | `src/Lifestone.Client/Session/Autopilot/AutopilotScenario.Ladder.cs:1091` | item 1 |
| `m5-panel-placement` | 1 | `src/Lifestone.Client/Session/Autopilot/AutopilotPanelDirector.cs:23` | M7 |
| `m5-portal-retie-route` | 11 | `src/Lifestone.Client/Session/Autopilot/AutopilotScenario.cs:1731` | item 4 |
| `m5-station-defend` | 2 | `src/Lifestone.Client/Session/Scenarios/HuntScenario.SelfDefence.cs:15` | item 6 |
| `m6-7-i-door-back` | 1 | `src/Lifestone.Client/Session/Autopilot/RecoveryTable.cs:61` | m6-plan-history.md (named) |
| `m6-abode-fight-live` | 8 | `src/Lifestone.Client/Session/Grounds/ladder/war-mage.json:16` | unplaced |
| `m6-abode-lower-level` | 20 | `src/Lifestone.Client/Session/Grounds/ladder/war-mage.json:487` | unplaced |
| `m6-abode-pockets` | 1 | `src/Lifestone.Client/Session/Grounds/ladder/war-mage.json:487` | m6-plan.md section 9 (named) |
| `m6-academy-sentry-percent` | 6 | `src/Lifestone.Client/Session/Autopilot/AutopilotScenario.Ladder.cs:284` | m6-plan-history.md (named) |
| `m6-account-formula-callers` | 5 | `src/Lifestone.Client/Session/Autopilot/AutopilotScenario.cs:531` | m6-plan-history.md (named) |
| `m6-acid-protection` | 1 | `src/Lifestone.Client/Session/Grounds/profiles/tusker-temple-20-40.json:1834` | m6-plan.md section 9 (named) |
| `m6-alabree-element` | 2 | `src/Lifestone.Client/Session/Grounds/profiles/cave-of-alabree.json:11` | m6-plan-history.md (named) |
| `m6-alabree-supplies` | 1 | `src/Lifestone.Client/Session/Grounds/profiles/cave-of-alabree.json:18` | m6-plan-history.md (named) |
| `m6-alabree-young` | 1 | `src/Lifestone.Client/Session/Grounds/profiles/cave-of-alabree.json:11` | m6-plan-history.md (named) |
| `m6-armor-scarab-reach` | 5 | `src/Lifestone.Client/Session/Grounds/scriveners.json:7` | unplaced |
| `m6-bank-book-checkpoint` | 1 | `src/Lifestone.Client/Session/Autopilot/AutopilotCheckpoint.cs:503` | unplaced |
| `m6-barracks-trap-radius` | 1 | `tests/Lifestone.Client.Tests/Session/Grounds/BarracksLayoutTests.cs:53` | m6-plan.md section 9 (named) |
| `m6-bench-death-anim` | 1 | `tests/Lifestone.Client.Tests/Session/Grounds/WalkBench.cs:40` | unplaced |
| `m6-buffbot-den-job` | 2 | `src/Lifestone.Client/Session/Autopilot/AutopilotScenario.BuffBot.cs:366` | unplaced |
| `m6-buffbot-towns` | 2 | `src/Lifestone.Client/Session/Autopilot/AutopilotScenario.BuffBot.cs:232` | m6-plan-history.md (named) |
| `m6-burrow-16-live` | 1 | `src/Lifestone.Client/Session/Grounds/profiles/tusker-burrow.json:1178` | m6-plan-history.md (named) |
| `m6-burrow-walk` | 1 | `src/Lifestone.Client/Session/Grounds/profiles/tusker-burrow.json:8` | m6-plan.md section 9 (named) |
| `m6-buy-trip-seller` | 6 | `src/Lifestone.Client/Session/Grounds/profiles/tusker-abode.json:959` | m6-plan-history.md (named) |
| `m6-cave-big-packs` | 1 | `src/Lifestone.Client/Session/Grounds/ladder/war-mage.json:16` | m6-plan-history.md (named) |
| `m6-cave-doorway-0113-0114` | 4 | `src/Lifestone.Client/Session/Grounds/ladder/war-mage.json:437` | m6-plan.md section 9 (named) |
| `m6-cave-fight-live` | 1 | `src/Lifestone.Client/Session/Grounds/profiles/tusker-cave.json:1358` | m6-plan-history.md (named) |
| `m6-cave-pack` | 1 | `src/Lifestone.Client/Session/Grounds/ladder/war-mage.json:435` | m6-plan-history.md (named) |
| `m6-cave-rung-swap` | 2 | `src/Lifestone.Client/Session/Grounds/ladder/war-mage.json:437` | m6-plan.md section 9 (named) |
| `m6-cavern-doorway-0207-0206` | 2 | `src/Lifestone.Client/Session/Grounds/ladder/war-mage.json:438` | m6-plan.md section 9 (named) |
| `m6-cavern-ground-probe-0209` | 1 | `src/Lifestone.Client/Session/Grounds/profiles/tusker-cavern.json:8` | m6-plan-history.md (named) |
| `m6-climber-strength` | 11 | `src/Lifestone.Client/Session/Grounds/profiles/holtburg-outskirts.json:18` | m6-plan.md section 9 (named) |
| `m6-cmd-learn-spell` | 7 | `src/Lifestone.Client/Session/Autopilot/Commands/CommandRegistry.cs:179` | unplaced |
| `m6-cmd-sell-only` | 2 | `src/Lifestone.Client/Session/Autopilot/Commands/CommandRegistry.cs:177` | unplaced |
| `m6-component-loss-iii-v` | 9 | `src/Lifestone.Client/Session/Grounds/profiles/tusker-abode.json:18` | m6-plan.md section 9 (named) |
| `m6-confirm-unclosed` | 1 | `src/Lifestone.Client/Session/Autopilot/AutopilotScenario.Ladder.cs:3283` | m6-plan-history.md (named) |
| `m6-crater-caves-lower` | 2 | `src/Lifestone.Client/Session/Grounds/profiles/crater-caves.json:20` | unplaced |
| `m6-credit-need` | 5 | `src/Lifestone.Client/Session/Autopilot/AutopilotScenario.JobNeeds.cs:17` | unplaced |
| `m6-credit-plan-dats` | 2 | `src/Lifestone.Client/Session/Autopilot/AutopilotScenario.Ladder.cs:1112` | m6-plan-history.md (named) |
| `m6-derived-fight-wiring` | 1 | `src/Lifestone.Client/Session/Grounds/profiles/tusker-barracks.json:1298` | unplaced |
| `m6-derived-supplies` | 16 | `src/Lifestone.Client/Session/Grounds/profiles/tusker-armory.json:18` | unplaced |
| `m6-dungeon-account-formula` | 10 | `src/Lifestone.Client/Session/Grounds/profiles/cave-of-alabree.json:17` | m6-plan.md section 9 (named) |
| `m6-dungeon-band` | 8 | `src/Lifestone.Client/Session/Grounds/Ladder.cs:131` | m6-plan.md section 9 (named) |
| `m6-ecutha-stop-point` | 3 | `src/Lifestone.Client/Session/Grounds/profiles/black-spawn-den-aluvian.json:15` | item 4 |
| `m6-element-immune` | 4 | `src/Lifestone.Client/Session/Grounds/GroundWants.cs:37` | unplaced |
| `m6-fee-own-burn` | 2 | `src/Lifestone.Client/Session/Grounds/BuffBotFee.cs:25` | unplaced |
| `m6-fight-element-line` | 14 | `src/Lifestone.Client/Session/Autopilot/AutopilotScenario.Ladder.cs:842` | m6-plan.md section 9 (named) |
| `m6-floor-line-seller` | 3 | `src/Lifestone.Client/Session/Grounds/profiles/crater-caves.json:18` | unplaced |
| `m6-floor-needs-loot` | 5 | `src/Lifestone.Client/Session/Autopilot/AutopilotScenario.cs:2211` | m6-plan-history.md (named) |
| `m6-floor-vendorless-ground` | 3 | `src/Lifestone.Client/Session/Autopilot/StartupAudit.cs:472` | m6-plan-history.md (named) |
| `m6-gate-past-the-cave` | 3 | `src/Lifestone.Client/Session/Grounds/profiles/tusker-temple-20-40.json:1834` | m6-plan-history.md (named) |
| `m6-grocer-stop-point` | 16 | `src/Lifestone.Client/Session/Grounds/profiles/black-spawn-den-aluvian.json:15` | unplaced |
| `m6-ground-fields` | 7 | `src/Lifestone.Client/Session/Grounds/HuntingGround.cs:54` | item 3 (M6 3 doc, §9 "New in item 3": `f10-target-attributes |
| `m6-ground-live-facts` | 24 | `src/Lifestone.Client/Session/Grounds/AutoGround.cs:308` | item 3 (M6 3 doc, §9 "New in item 3": `f10-target-attributes |
| `m6-ground-route` | 15 | `src/Lifestone.Client/Session/Autopilot/AutopilotTravelRule.cs:49` | m6-plan-history.md (named) |
| `m6-habitat-big-packs` | 1 | `src/Lifestone.Client/Session/Grounds/profiles/tusker-habitat.json:1106` | unplaced |
| `m6-habitat-fight-live` | 1 | `src/Lifestone.Client/Session/Grounds/profiles/tusker-habitat.json:1106` | unplaced |
| `m6-health-tincture-trip` | 9 | `src/Lifestone.Client/Session/Grounds/profiles/tusker-burrow.json:18` | unplaced |
| `m6-hills-citadel` | 4 | `src/Lifestone.Client/Session/Grounds/ladder/war-mage.json:469` | m6-plan.md section 9 (named) |
| `m6-holding-gift-live` | 2 | `src/Lifestone.Client/Session/Grounds/profiles/tusker-holding.json:10` | unplaced |
| `m6-holding-plates` | 3 | `src/Lifestone.Client/Session/Grounds/profiles/tusker-holding.json:10` | m6-plan.md section 9 (named) |
| `m6-holding-pockets` | 1 | `src/Lifestone.Client/Session/Grounds/profiles/tusker-holding.json:8` | m6-plan.md section 9 (named) |
| `m6-holding-spell-vii-crossing` | 1 | `tests/Lifestone.Client.Tests/Session/Grounds/HoldingKitTests.cs:131` | m6-plan.md section 9 (named) |
| `m6-holding-supplies` | 1 | `tests/Lifestone.Client.Tests/Session/Grounds/HoldingKitTests.cs:117` | m6-plan.md section 9 (named) |
| `m6-holding-walk` | 1 | `src/Lifestone.Client/Session/Grounds/profiles/tusker-holding.json:8` | m6-plan.md section 9 (named) |
| `m6-hunt-tapers-restart` | 1 | `src/Lifestone.Client/Session/Autopilot/OrderLeases.cs:134` | unplaced |
| `m6-island-vendors` | 35 | `src/Lifestone.Client/Session/Grounds/profiles/cave-of-alabree.json:15` | m6-plan.md section 9 (named) |
| `m6-island-water-run` | 2 | `src/Lifestone.Client/Session/Grounds/Ladder.cs:267` | m6-plan.md section 9 (named) |
| `m6-item-master-stops` | 2 | `src/Lifestone.Client/Session/Grounds/scriveners.json:3` | unplaced |
| `m6-job-bolt-unbought` | 1 | `src/Lifestone.Client/Session/Autopilot/AutopilotScenario.JobNeeds.cs:326` | unplaced |
| `m6-kill-task-gate` | 1 | `src/Lifestone.Client/Session/Autopilot/RungOwner.cs:713` | unplaced |
| `m6-ladder-buff-profile` | 1 | `src/Lifestone.Client/Session/Autopilot/AutopilotScenario.Ladder.cs:890` | m6-plan-history.md (named) |
| `m6-ladder-move-on` | 5 | `src/Lifestone.Client/Session/Autopilot/AutopilotScenario.Ladder.cs:710` | m6-plan.md section 9 (named) |
| `m6-lifestone-covered-a-failure` | 3 | `src/Lifestone.Client/Session/Autopilot/AutopilotScenario.LastResort.cs:71` | unplaced |
| `m6-live-position-reach` | 3 | `src/Lifestone.Client/Session/Scenarios/AttackWatch.cs:15` | unplaced |
| `m6-mana-scarab-route` | 2 | `src/Lifestone.Client/Session/Grounds/scriveners.json:8` | unplaced |
| `m6-menu-round` | 2 | `src/Lifestone.Client/Session/Autopilot/AutopilotJobs.cs:45` | m6-plan-history.md (named) |
| `m6-monyra-stop-point` | 2 | `src/Lifestone.Client/Session/Grounds/profiles/black-spawn-den-aluvian.json:15` | item 4 |
| `m6-neydisa-network-front` | 2 | `src/Lifestone.Client/Session/Grounds/profiles/tusker-cave.json:906` | m6-plan-history.md (named) |
| `m6-neydisa-walk` | 3 | `src/Lifestone.Client/Session/Grounds/profiles/tusker-cave.json:906` | m6-plan-history.md (named) |
| `m6-orphan-standing` | 1 | `src/Lifestone.Client/Session/Autopilot/AutopilotScenario.BodyApart.cs:27` | m6-plan-history.md (named) |
| `m6-outskirts-account-formula` | 1 | `src/Lifestone.Client/Session/Grounds/profiles/holtburg-outskirts.json:17` | m6-plan-history.md (named) |
| `m6-outskirts-loot` | 1 | `src/Lifestone.Client/Session/Grounds/profiles/holtburg-outskirts.json:645` | m6-plan-history.md (named) |
| `m6-outskirts-profile` | 5 | `src/Lifestone.Client/Session/Grounds/ladder/war-mage.json:310` | m6-plan-history.md (named) |
| `m6-pack-past-the-cave` | 6 | `src/Lifestone.Client/Session/Grounds/ladder/war-mage.json:485` | m6-plan-history.md (named) |
| `m6-protection-line-other-types` | 3 | `src/Lifestone.Client/Session/Grounds/scriveners.json:7` | m6-plan-history.md (named) |
| `m6-purse-note-count` | 12 | `src/Lifestone.Client/Session/Grounds/profiles/holtburg-outskirts.json:18` | m6-plan.md section 9 (named) |
| `m6-quarters-walk` | 1 | `src/Lifestone.Client/Session/Grounds/profiles/tusker-quarters.json:8` | m6-plan.md section 9 (named) |
| `m6-race-lost-place` | 1 | `src/Lifestone.Client/Session/Autopilot/RaceLostRoute.cs:70` | unplaced |
| `m6-race-lost-report-exception` | 1 | `src/Lifestone.Client/Session/Autopilot/RaceLostRoute.cs:133` | unplaced |
| `m6-race-lost-route-kept` | 1 | `src/Lifestone.Client/Session/Autopilot/RaceLostRoute.cs:109` | unplaced |
| `m6-race-lost-route-unknown` | 2 | `src/Lifestone.Client/Session/Autopilot/RaceLostRoute.cs:49` | unplaced |
| `m6-recall-components-stock` | 20 | `src/Lifestone.Client/Session/Grounds/profiles/black-spawn-den-aluvian.json:15` | m6-plan-history.md (named) |
| `m6-redoubt-alternate` | 3 | `src/Lifestone.Client/Session/Grounds/ladder/war-mage.json:311` | unplaced |
| `m6-redoubt-gallery-slot` | 3 | `src/Lifestone.Client/Session/Grounds/profiles/holtburg-redoubt.json:20` | unplaced |
| `m6-redoubt-loot-radius` | 1 | `src/Lifestone.Client/Session/Grounds/profiles/holtburg-redoubt.json:996` | unplaced |
| `m6-redoubt-move-on` | 1 | `src/Lifestone.Client/Session/Grounds/ladder/war-mage.json:312` | unplaced |
| `m6-redoubt-sale-trip` | 1 | `src/Lifestone.Client/Session/Grounds/profiles/holtburg-redoubt.json:996` | unplaced |
| `m6-redoubt-supplies` | 1 | `src/Lifestone.Client/Session/Grounds/profiles/holtburg-redoubt.json:18` | unplaced |
| `m6-retreat-balcony` | 2 | `src/Lifestone.Client/Session/Grounds/ladder/war-mage.json:355` | unplaced |
| `m6-retreat-fight-aside` | 1 | `src/Lifestone.Client/Session/Autopilot/AutopilotScenario.Retreat.cs:245` | m6-plan-history.md (named) |
| `m6-retreat-live` | 4 | `src/Lifestone.Client/Session/Grounds/ladder/war-mage.json:16` | unplaced |
| `m6-retreat-pockets` | 2 | `src/Lifestone.Client/Session/Grounds/profiles/tusker-retreat.json:8` | unplaced |
| `m6-retreat-sets-ground-aside` | 2 | `src/Lifestone.Client/Session/Autopilot/AutopilotScenario.Retreat.cs:507` | unplaced |
| `m6-run-tag-host` | 1 | `src/Lifestone.Client/Session/Autopilot/AutopilotOptions.cs:302` | m6-plan-history.md (named) |
| `m6-run-walk-rate-unread` | 1 | `src/Lifestone.Client/Session/Autopilot/AutopilotScenario.Ladder.cs:941` | unplaced |
| `m6-rung-target-margin` | 1 | `src/Lifestone.Client/Session/Autopilot/AutopilotScenario.Ladder.cs:878` | m6-plan-history.md (named) |
| `m6-self-buff-lines-v-vi` | 3 | `src/Lifestone.Client/Session/Grounds/scriveners.json:7` | m6-plan-history.md (named) |
| `m6-silver-fallback` | 3 | `src/Lifestone.Client/Session/Grounds/profiles/tusker-habitat.json:774` | unplaced |
| `m6-survival-fight` | 1 | `tests/Lifestone.Client.Tests/Session/Autopilot/SurvivalLayerTests.cs:109` | unplaced |
| `m6-target-stamina-unread` | 6 | `src/Lifestone.Client/Session/Autopilot/SurvivalRule.cs:62` | m6-plan-history.md (named) |
| `m6-task-quest-unknown` | 1 | `src/Lifestone.Client/Session/Autopilot/AutopilotScenario.Jobs.cs:150` | m6-plan-history.md (named) |
| `m6-temple-fight-live` | 1 | `src/Lifestone.Client/Session/Grounds/profiles/tusker-temple-20-40.json:1834` | m6-plan-history.md (named) |
| `m6-tethana-supplies` | 6 | `src/Lifestone.Client/Session/Grounds/profiles/tusker-temple-fort-tethana.json:18` | item 4 |
| `m6-town-stock-live` | 9 | `src/Lifestone.Client/Session/Grounds/profiles/tusker-abode.json:917` | unplaced |
| `m6-trade-window` | 1 | `tests/Lifestone.Client.Tests/Session/Autopilot/AutopilotFullAuditTests.cs:245` | M7 (`m6-trade-window`: LAN later) |
| `m6-trial-gate` | 1 | `src/Lifestone.Client/Session/Autopilot/RungOwner.cs:1369` | unplaced |
| `m6-tusk-pull` | 5 | `src/Lifestone.Client/Session/Grounds/HuntingGround.cs:1110` | m6-plan-history.md (named) |
| `m6-tusk-pull-live` | 4 | `src/Lifestone.Client/Session/Grounds/profiles/tusker-burrow.json:1178` | m6-plan-history.md (named) |
| `m6-tusk-unprofiled-grounds` | 2 | `tests/Lifestone.Client.Tests/Session/Autopilot/BarracksArmoryRungTests.cs:128` | m6-plan-history.md (named) |
| `m6-vitae-burn-restart` | 1 | `src/Lifestone.Client/Session/Autopilot/VitaeBurn.cs:12` | unplaced |
| `m6-vitals-policy-off` | 1 | `src/Lifestone.Client/Session/Grounds/LadderVitalsPolicy.cs:35` | unplaced |
| `m7-already-rebuff-bot` | 1 | `src/Lifestone.Client/Session/Autopilot/Commands/CommandRunner.cs:1871` | unplaced |
| `m7-book-coalesce-ms` | 3 | `src/Lifestone.Client/Session/Autopilot/Commands/CommandRunner.Book.cs:321` | unplaced |
| `m7-cut-retries` | 4 | `src/Lifestone.Client/Session/Autopilot/Commands/CommandRunner.cs:1809` | unplaced |
| `m7-desk-reopen-s` | 4 | `src/Lifestone.Client/Session/Autopilot/Instructions/InstructionLimits.cs:39` | unplaced |
| `m7-desk-reopens` | 5 | `src/Lifestone.Client/Session/Autopilot/Instructions/InstructionLimits.cs:42` | unplaced |
| `m7-equip-best-copy` | 6 | `src/Lifestone.Client/Session/Autopilot/Instructions/Kinds/Equip.cs:13` | unplaced |
| `m7-history` | 2 | `src/Lifestone.Client/Session/Autopilot/Commands/CommandRunner.cs:1702` | unplaced |
| `m7-instr-dig` | 1 | `tests/Lifestone.Client.Tests/Session/Autopilot/Instructions/InstructBodyTests.cs:135` | unplaced |
| `m7-instr-equip-best` | 4 | `src/Lifestone.Client/Session/Autopilot/Commands/CommandRegistry.cs:207` | unplaced |
| `m7-instr-get-ground` | 8 | `src/Lifestone.Client/Session/Autopilot/Commands/CommandRegistry.cs:216` | unplaced |
| `m7-instr-get-world-object` | 7 | `src/Lifestone.Client/Session/Autopilot/Commands/CommandRegistry.cs:216` | unplaced |
| `m7-instr-give-unpaired` | 3 | `src/Lifestone.Client/Session/Autopilot/Instructions/Kinds/Give.cs:14` | unplaced |
| `m7-instr-hold-home` | 4 | `src/Lifestone.Client/Session/Autopilot/Instructions/PolicyBody.cs:161` | unplaced |
| `m7-instr-pin-wcid` | 3 | `src/Lifestone.Client/Session/Autopilot/Instructions/Kinds/Equip.cs:14` | unplaced |
| `m7-instr-use-check` | 3 | `src/Lifestone.Client/Session/Autopilot/Instructions/Kinds/Use.cs:11` | unplaced |
| `m7-item-life` | 6 | `src/Lifestone.Client/Session/Autopilot/Commands/CommandRunner.cs:2371` | unplaced |
| `m7-item-source` | 2 | `src/Lifestone.Client/Session/Autopilot/Instructions/ItemSources.cs:19` | unplaced |
| `m7-lease-progress-s` | 3 | `src/Lifestone.Client/Session/Autopilot/Instructions/InstructionLimits.cs:34` | unplaced |
| `m7-nearby-cap` | 3 | `src/Lifestone.Client/Session/Autopilot/Steer/SteerLimits.cs:25` | unplaced |
| `m7-nearby-s` | 5 | `src/Lifestone.Client/Session/Autopilot/Steer/OrderDesk.cs:1121` | unplaced |
| `m7-place-a9b3` | 6 | `src/Lifestone.Client/Session/Autopilot/AutopilotScenario.cs:1268` | unplaced |
| `m7-place-arrival` | 1 | `src/Lifestone.Client/Session/Autopilot/Instructions/Kinds/Go.cs:261` | unplaced |
| `m7-policy-cap` | 9 | `src/Lifestone.Client/Session/Autopilot/Commands/CommandRunner.Policy.cs:100` | unplaced |
| `m7-queue-cap` | 3 | `src/Lifestone.Client/Session/Autopilot/Commands/CommandRunner.cs:1341` | unplaced |
| `m7-queue-next-cap` | 3 | `src/Lifestone.Client/Session/Autopilot/Steer/SteerLimits.cs:13` | unplaced |
| `m7-resume-uncertain` | 4 | `src/Lifestone.Client/Session/Autopilot/Commands/CommandRunner.cs:1815` | unplaced |
| `m7-retrieve-koji` | 9 | `src/Lifestone.Client/Session/Autopilot/Commands/CommandRegistry.cs:223` | unplaced |
| `m7-s6-hunt-until` | 1 | `src/Lifestone.Client/Session/Autopilot/OrderLeases.cs:324` | unplaced |
| `m7-sheet-page` | 3 | `src/Lifestone.Client/Session/Autopilot/Steer/SteerLimits.cs:16` | unplaced |
| `m7-sheet-rows-max` | 3 | `src/Lifestone.Client/Session/Autopilot/Steer/SteerLimits.cs:20` | unplaced |
| `m7-target-guid` | 1 | `src/Lifestone.Client/Session/Autopilot/Instructions/PlaceStands.cs:424` | unplaced |
| `m7-vendor-facts` | 5 | `src/Lifestone.Client/Session/Autopilot/Instructions/ItemSources.cs:77` | unplaced |
| `m7-villa-purchase-decision` | 5 | `tests/Lifestone.Client.Tests/Session/Autopilot/AutopilotHostTests.Villa.cs:102` | unplaced |
| `maps-burst-mixes` | 5 | `src/Lifestone.Client/Session/Grounds/Maps/PackRules.cs:183` | unplaced |
| `maps-edge-kind` | 1 | `src/Lifestone.Client/Session/Grounds/Maps/DungeonMapBuilder.cs:393` | unplaced |
| `maps-empty-dungeon` | 4 | `src/Lifestone.Client/Session/Grounds/Maps/DungeonMapBuilder.cs:229` | unplaced |
| `maps-floorless-pit` | 1 | `tests/Lifestone.Client.Tests/Session/Grounds/Maps/LowerReservoirExitDatTests.cs:20` | unplaced |
| `maps-floorless-walks` | 4 | `src/Lifestone.Client/Session/Grounds/Maps/DungeonLegs.cs:149` | unplaced |
| `maps-hotspot-ways` | 1 | `src/Lifestone.Client/Session/Grounds/Maps/DatSpotWorld.cs:255` | unplaced |
| `maps-mana` | 1 | `src/Lifestone.Client/Session/Grounds/Maps/SpotRanking.cs:53` | unplaced |
| `maps-missing-arrival` | 1 | `src/Lifestone.Client/Session/Grounds/Maps/DungeonMapBuilder.cs:40` | unplaced |
| `maps-no-body` | 1 | `src/Lifestone.Client/Session/Grounds/Maps/SpotFacts.cs:96` | unplaced |
| `maps-object-setup` | 1 | `src/Lifestone.Client/Session/Grounds/Maps/SpotFacts.cs:121` | unplaced |
| `maps-plate-setup` | 3 | `src/Lifestone.Client/Session/Grounds/profiles/tusker-holding.json:1356` | unplaced |
| `maps-portal-walls` | 2 | `src/Lifestone.Client/Session/Grounds/Maps/DungeonMapBuilder.cs:326` | unplaced |
| `maps-read` | 1 | `src/Lifestone.Client/Session/Grounds/Maps/DungeonMapJson.cs:45` | unplaced |
| `maps-unreached` | 2 | `tests/Lifestone.Client.Tests/Session/Grounds/Maps/DungeonMapProfileTests.cs:39` | unplaced |
| `maps-version` | 2 | `src/Lifestone.Client/Session/Grounds/Maps/DungeonMapJson.cs:50` | unplaced |
| `maps-way-physics` | 1 | `tests/Lifestone.Client.Tests/Session/Grounds/AutoGroundTests.cs:1464` | unplaced |
| `moveto-parented-target` | 1 | `src/Lifestone.Client/Session/Scenarios/SessionTargetWorld.cs:20` | item 1 |
| `plate-crossing-kind` | 2 | `src/Lifestone.Client/Session/Grounds/PlateCrossingPrice.cs:123` | unplaced |
| `plate-crossing-sheet` | 1 | `tests/Lifestone.Client.Tests/Session/Grounds/AutoGroundTests.cs:1871` | unplaced |
| `rating-rung-rate` | 2 | `src/Lifestone.Client/Session/Grounds/ladder/war-mage.json:8` | unplaced |
| `route-cut-unnamed` | 1 | `src/Lifestone.Client/Session/Grounds/Maps/SpotRoute.cs:589` | unplaced |
| `route-dispel-items` | 1 | `src/Lifestone.Client/Session/Grounds/Maps/SpotRouteTraps.cs:205` | unplaced |
| `route-jumps` | 4 | `src/Lifestone.Client/Session/Grounds/Maps/SpotRoute.cs:110` | unplaced |
| `route-lever-above` | 1 | `src/Lifestone.Client/Session/Grounds/Maps/SpotRoute.cs:498` | unplaced |
| `route-no-exit` | 1 | `src/Lifestone.Client/Session/Grounds/Maps/SpotRoute.cs:655` | unplaced |
| `route-trap-kind` | 3 | `src/Lifestone.Client/Session/Grounds/Maps/SpotRouteTraps.cs:157` | unplaced |
| `route-trap-plates` | 3 | `src/Lifestone.Client/Session/Grounds/Maps/SpotRoute.cs:111` | unplaced |
| `route-trap-sheet` | 2 | `src/Lifestone.Client/Session/Grounds/Maps/SpotRouteTraps.cs:165` | unplaced |
| `sample` | 1 | `tests/Lifestone.Client.Tests/Session/Grounds/Maps/DungeonMapJsonTests.cs:24` | unplaced |
| `scroll-spells` | 1 | `src/Lifestone.Client/Session/Grounds/ScrollSpells.cs:37` | unplaced |
| `st16-academy-start` | 1 | `src/Lifestone.Client/Session/Scenarios/AcademyExitScenario.cs:82` | m6-plan-history.md (named) |
| `st16-exit-wing` | 1 | `src/Lifestone.Client/Session/Scenarios/AcademyExitScenario.cs:91` | m6-plan-history.md (named) |
| `st16-moveto-settle` | 1 | `src/Lifestone.Client/Session/Scenarios/RoutePlay.Exit.cs:492` | m6-plan-history.md (named) |
| `st16-refused-where` | 3 | `src/Lifestone.Client/Session/Scenarios/RoutePlay.Exit.cs:490` | m6-plan-history.md (named) |
| `st16-unmatched` | 1 | `src/Lifestone.Client/Session/Scenarios/RoutePlay.cs:165` | m6-plan-history.md (named) |
| `st16-which-portal` | 5 | `src/Lifestone.Client/Session/Scenarios/AcademyExitScenario.cs:28` | m6-plan-history.md (named) |
| `stats-death-killer` | 1 | `src/Lifestone.Client/Session/Autopilot/Steer/StatsRecord.cs:435` | unplaced |
| `stats-dot-statmod` | 1 | `src/Lifestone.Client/Session/Autopilot/Steer/StatsRecord.cs:517` | unplaced |
| `stats-kill-name` | 2 | `src/Lifestone.Client/Session/Autopilot/Steer/StatsRecord.cs:255` | unplaced |
| `stats-one-hit-health` | 2 | `src/Lifestone.Client/Session/Autopilot/Steer/StatsRecord.cs:409` | unplaced |
| `stats-one-hit-untied` | 2 | `src/Lifestone.Client/Session/Autopilot/Steer/StatsRecord.cs:322` | unplaced |
| `taper-line-player-setting` | 3 | `src/Lifestone.Client/Session/Grounds/AutoGround.cs:1006` | unplaced |
| `test` | 1 | `tests/Lifestone.Client.Tests/Session/Autopilot/LadderLineTests.cs:128` | m6-plan-history.md (named) |
| `threat-shadow-failed` | 8 | `src/Lifestone.Client/Session/Autopilot/AutopilotScenario.ThreatShadow.cs:47` | unplaced |
| `villa-status-unanswered` | 2 | `src/Lifestone.Client/Session/Autopilot/AutopilotScenario.Villa.cs:499` | unplaced |
| `villa-useful-cantrips` | 1 | `src/Lifestone.Client/Session/Autopilot/AutopilotScenario.Villa.cs:334` | unplaced |
| `wayfind-indoor` | 2 | `src/Lifestone.Client/Session/Scenarios/WayfindScenario.cs:33` | m6-plan-history.md (named) |
| `wayfind-indoor-default` | 4 | `src/Lifestone.Client/Session/Scenarios/WayfindOptions.cs:70` | item 4 |

### Tests and tooling (18 names)

| TODO name | Tags | First place | Placed by the plan |
|---|---|---|---|
| `dora-hop-quest` | 1 | `tools/dora.ps1:183` | unplaced |
| `dora-walk-route` | 2 | `tools/dora.ps1:29` | unplaced |
| `dungeon-fit-pack-rounds` | 1 | `tools/dungeon-fit.ps1:527` | unplaced |
| `fight-sim-her-drift` | 3 | `tools/dungeon-fit.ps1:649` | unplaced |
| `loot-table-ace-random` | 2 | `tools/loot-table/AceOffline.cs:77` | unplaced |
| `loot-table-ground` | 1 | `tools/loot-table/Sampler.cs:74` | unplaced |
| `loot-table-name` | 1 | `tools/loot-table/Sampler.cs:109` | unplaced |
| `loot-table-no-creatures` | 1 | `tools/loot-table/Sampler.cs:152` | unplaced |
| `m5-loot-buyprice-wire` | 3 | `tests/Lifestone.Loopback.Tests/Session/DenMeasureLiveTests.cs:55` | item 2 |
| `m5-measure-dir` | 1 | `tests/Lifestone.Loopback.Tests/Session/DenMeasureLiveTests.cs:163` | item 0 |
| `m5-scrivener-distance` | 1 | `tests/Lifestone.Loopback.Tests/Session/WorldSqlDump.cs:248` | item 1 |
| `m5-wing-death-recovery` | 1 | `tests/Lifestone.Loopback.Tests/Session/DenMeasureLiveTests.cs:849` | item 6 |
| `m6-facility-hub-rooms` | 1 | `tests/Lifestone.Loopback.Tests/Session/TrophyRunRead.cs:29` | m6-plan-history.md (named) |
| `m6-lowrung-loopback-book` | 3 | `tests/Lifestone.Loopback.Tests/Session/ClimberBook.cs:7` | m6-plan-history.md (named) |
| `m6-quest-loopbacks-wield` | 6 | `tests/Lifestone.Loopback.Tests/Session/CasterWield.cs:28` | m6-plan-history.md (named) |
| `retail-oracle-world` | 3 | `tools/retail-oracle/World.cs:180` | unplaced |
| `servermod` | 1 | `tests/Lifestone.ServerMod.Tests/ModSourceTests.cs:300` | unplaced |
| `uicheck-hidpi-split` | 1 | `tools/smoke.ps1:238` | M7 |

### Tests and tooling (the stand-in) (62 names)

| TODO name | Tags | First place | Placed by the plan |
|---|---|---|---|
| `barber-standin-description` | 2 | `src/Lifestone.Client/Session/StandIn/StandInWorld.Barber.cs:55` | unplaced |
| `barber-standin-empyrean` | 1 | `src/Lifestone.Client/Session/StandIn/StandInWorld.Barber.cs:86` | unplaced |
| `g7-standin-where` | 1 | `src/Lifestone.Client/Session/StandIn/StandInWorld.cs:222` | unplaced |
| `m3-standin-cast-components` | 2 | `src/Lifestone.Client/Session/StandIn/StandInWorld.Actions.cs:35` | unplaced |
| `m3-standin-cast-gestures` | 1 | `src/Lifestone.Client/Session/StandIn/StandInWorld.Cast.cs:24` | unplaced |
| `m3-standin-cast-mana` | 4 | `src/Lifestone.Client/Session/StandIn/StandInWorld.Actions.cs:35` | unplaced |
| `m3-standin-cast-plan` | 6 | `src/Lifestone.Client/Session/StandIn/StandInVisit.cs:179` | unplaced |
| `m3-standin-cast-plan-lazy` | 4 | `src/Lifestone.Client/Session/StandIn/StandInVisit.cs:184` | unplaced |
| `m3-standin-corpse-weenie` | 1 | `src/Lifestone.Client/Session/StandIn/StandInWorld.Death.cs:85` | unplaced |
| `m3-standin-death-items` | 2 | `src/Lifestone.Client/Session/StandIn/StandInWorld.Death.cs:241` | unplaced |
| `m3-standin-item-enchantments` | 1 | `src/Lifestone.Client/Session/StandIn/StandInWorld.Cast.cs:389` | unplaced |
| `m3-standin-lifestone-weenie` | 2 | `src/Lifestone.Client/Session/StandIn/StandInVisit.cs:46` | unplaced |
| `m3-standin-objdesc-on-wield` | 2 | `src/Lifestone.Client/Session/StandIn/StandInVisit.cs:208` | unplaced |
| `m3-standin-object-sizes` | 1 | `src/Lifestone.Client/Session/StandIn/StandInWorld.Combat.cs:36` | unplaced |
| `m3-standin-probe-spellbook` | 1 | `src/Lifestone.Client/Session/StandIn/StandInVisit.cs:379` | unplaced |
| `m3-standin-projectile-model` | 6 | `src/Lifestone.Client/Session/StandIn/StandInVisit.cs:192` | unplaced |
| `m3-standin-projectile-range` | 1 | `src/Lifestone.Client/Session/StandIn/StandInWorld.Combat.cs:33` | unplaced |
| `m3-standin-projectile-weenies` | 2 | `src/Lifestone.Client/Session/StandIn/StandInWorld.Combat.cs:248` | unplaced |
| `m3-standin-raise-chat` | 2 | `src/Lifestone.Client/Session/StandIn/StandInWorld.Stats.cs:14` | unplaced |
| `m3-standin-recorded-xp` | 2 | `src/Lifestone.Client/Session/StandIn/StandInVisit.cs:847` | unplaced |
| `m3-standin-side-pack-contents` | 1 | `src/Lifestone.Client/Session/StandIn/RecordedDescription.cs:28` | unplaced |
| `m3-standin-skill-names` | 3 | `src/Lifestone.Client/Session/StandIn/StandInWorld.Stats.cs:15` | unplaced |
| `m3-standin-spell-statmods` | 2 | `src/Lifestone.Client/Session/StandIn/StandInWorld.Actions.cs:34` | unplaced |
| `m3-standin-spell-table` | 3 | `src/Lifestone.Client/Session/StandIn/StandInVisit.cs:173` | unplaced |
| `m3-standin-unknown-item-setup` | 1 | `src/Lifestone.Client/Session/StandIn/StandInWorld.Tools.cs:264` | unplaced |
| `m3-standin-vital-spell-table` | 2 | `src/Lifestone.Client/Session/StandIn/StandInWorld.Cast.cs:441` | unplaced |
| `m3-standin-wield-parent` | 2 | `src/Lifestone.Client/Session/StandIn/StandInWorld.Wield.cs:11` | unplaced |
| `m3-standin-wield-rules` | 1 | `src/Lifestone.Client/Session/StandIn/StandInWorld.Actions.cs:119` | unplaced |
| `m3-standin-xp-table` | 3 | `src/Lifestone.Client/Session/StandIn/StandInVisit.cs:167` | unplaced |
| `m4-ge-02bd` | 1 | `src/Lifestone.Client/Session/StandIn/StandInWorld.Vendor.cs:454` | M7 |
| `m4-standin-art-missing` | 10 | `src/Lifestone.Client/Session/StandIn/StandInWeenieArt.cs:21` | unplaced |
| `m4-standin-attack` | 2 | `src/Lifestone.Client/Session/StandIn/StandInResponder.cs:253` | unplaced |
| `m4-standin-death-animation` | 1 | `src/Lifestone.Client/Session/StandIn/StandInWorld.Death.cs:51` | unplaced |
| `m4-standin-give-amount` | 1 | `src/Lifestone.Client/Session/StandIn/StandInWorld.Moves.cs:582` | unplaced |
| `m4-standin-give-emotes` | 1 | `src/Lifestone.Client/Session/StandIn/StandInWorld.Moves.cs:60` | unplaced |
| `m4-standin-heal` | 6 | `src/Lifestone.Client/Session/StandIn/StandInResponder.cs:248` | unplaced |
| `m4-standin-heal-band` | 1 | `src/Lifestone.Client/Session/StandIn/StandInWorld.Heal.cs:344` | unplaced |
| `m4-standin-heal-items` | 4 | `src/Lifestone.Client/Session/StandIn/StandInVisit.cs:244` | unplaced |
| `m4-standin-heal-skill` | 2 | `src/Lifestone.Client/Session/StandIn/StandInWorld.Heal.cs:94` | unplaced |
| `m4-standin-heal-xp` | 1 | `src/Lifestone.Client/Session/StandIn/StandInWorld.Heal.cs:377` | unplaced |
| `m4-standin-item-burden` | 3 | `src/Lifestone.Client/Session/StandIn/StandInWorld.Moves.cs:164` | unplaced |
| `m4-standin-item-moves` | 2 | `src/Lifestone.Client/Session/StandIn/StandInResponder.cs:278` | unplaced |
| `m4-standin-lights-status` | 1 | `src/Lifestone.Client/Session/StandIn/StandInWorld.Tools.cs:273` | unplaced |
| `m4-standin-potion-busy` | 1 | `src/Lifestone.Client/Session/StandIn/StandInWorld.Heal.cs:437` | unplaced |
| `m4-standin-pyreals` | 5 | `src/Lifestone.Client/Session/StandIn/StandInVisit.cs:252` | unplaced |
| `m4-standin-shortcut-spell` | 3 | `src/Lifestone.Client/Session/StandIn/RecordedDescription.cs:316` | unplaced |
| `m4-standin-start-vitals` | 8 | `src/Lifestone.Client/Session/StandIn/StandInVisit.cs:259` | unplaced |
| `m4-standin-unwield-sound` | 1 | `src/Lifestone.Client/Session/StandIn/StandInWorld.Actions.cs:518` | unplaced |
| `m4-standin-vendor` | 3 | `src/Lifestone.Client/Session/StandIn/StandInResponder.cs:295` | unplaced |
| `m5-6-standin-lock-create` | 1 | `src/Lifestone.Client/Session/StandIn/StandInWorld.Retail6.cs:349` | M7 (standing rule) |
| `m5-6-standin-marketplace` | 1 | `src/Lifestone.Client/Session/StandIn/StandInWorld.Retail6.cs:92` | M7 (standing rule) |
| `m5-6-standin-recall-length` | 1 | `src/Lifestone.Client/Session/StandIn/StandInWorld.Retail6.cs:42` | M7 (standing rule) |
| `q7-weenie-shades` | 1 | `src/Lifestone.Client/Session/StandIn/StandInWorld.Tools.cs:62` | m6-plan-history.md (named) |
| `quest-standin-contracts` | 3 | `src/Lifestone.Client/Session/StandIn/StandInWorld.Contracts.cs:22` | unplaced |
| `s15-standin-titles` | 3 | `src/Lifestone.Client/Session/StandIn/StandInWorld.Titles.cs:17` | unplaced |
| `s23-cloak-toggle-action` | 1 | `tests/Lifestone.Client.Tests/Session/StandIn/StandInOptionsTests.cs:107` | unplaced |
| `salvage-standin-bag-row` | 1 | `src/Lifestone.Client/Session/StandIn/StandInWorld.Salvage.cs:227` | unplaced |
| `stand-in-ace-commands` | 2 | `src/Lifestone.Client/Session/StandIn/StandInWorld.cs:194` | unplaced |
| `standin-allegiance-patron-confirm` | 1 | `src/Lifestone.Client/Session/StandIn/StandInWorld.Allegiance.cs:112` | unplaced |
| `standin-single-option` | 2 | `src/Lifestone.Client/Session/StandIn/StandInWorld.Options.cs:21` | unplaced |
| `trade-standin-moveto` | 1 | `src/Lifestone.Client/Session/StandIn/StandInWorld.Trade.cs:74` | unplaced |
| `ui-gap-standin-ianto-timing` | 1 | `src/Lifestone.Client/Session/StandIn/StandInWorld.Vendor.cs:252` | unplaced |

### Walk and travel (131 names)

| TODO name | Tags | First place | Placed by the plan |
|---|---|---|---|
| `chest-use-range` | 2 | `src/Lifestone.Client/Session/Scenarios/Journey/HoltburgStations.cs:242` | unplaced |
| `d25-server-object-host` | 4 | `src/Lifestone.Client/Movement/Wayfinding/DoorCrossings.cs:147` | m6-plan-history.md (named) |
| `door-extent-host` | 4 | `src/Lifestone.Client/Session/Scenarios/Journey/HeadlessJourneyRunnerHost.cs:105` | unplaced |
| `door-lever` | 23 | `src/Lifestone.Client/Movement/Wayfinding/NavRunner.cs:1883` | m6-plan-history.md (named) |
| `door-lever-stair` | 1 | `tests/Lifestone.Client.Tests/Movement/Wayfinding/LeverDoorWalkDatTests.cs:80` | unplaced |
| `door-locked-replan` | 4 | `src/Lifestone.Client/Movement/Wayfinding/NavRunner.cs:1802` | item 8 (the fetches' keyed rooms) |
| `door-locked-unknown` | 3 | `src/Lifestone.Client/Movement/Wayfinding/DoorCrossings.cs:158` | item 8 (the fetches' keyed rooms) |
| `dungeon-legs-skills` | 2 | `src/Lifestone.Client/Session/Scenarios/Journey/JourneyLegPlanner.cs:410` | unplaced |
| `engine-bestiary-cattle` | 3 | `src/Lifestone.Client/Movement/Wayfinding/CreatureAwareness.cs:112` | unplaced |
| `engine-quest-old-loop` | 1 | `src/Lifestone.Client/Session/Scenarios/Journey/QuestStepLeg.cs:455` | unplaced |
| `engine-quest-skirmish-watch` | 2 | `src/Lifestone.Client/Session/Scenarios/Journey/QuestStepLeg.Skirmish.cs:24` | unplaced |
| `hop-use-reach` | 2 | `src/Lifestone.Client/Movement/Wayfinding/NavRunner.UseHandOver.cs:270` | unplaced |
| `j4-hunt-character` | 1 | `src/Lifestone.Client/Session/Scenarios/Journey/JourneyStations.cs:963` | item 0's sweep |
| `j4-station-kind` | 2 | `src/Lifestone.Client/Session/Scenarios/Journey/JourneyStations.cs:771` | item 0 |
| `journey-ground-option` | 1 | `src/Lifestone.Client/Session/Scenarios/Journey/JourneyTravel.cs:102` | unplaced |
| `m4-journey-buffed` | 2 | `src/Lifestone.Client/Session/Scenarios/Journey/ScenarioStation.cs:66` | item 4 |
| `m4-journey-catalog` | 2 | `tests/Lifestone.Client.Tests/Session/Journey/J1JourneyRig.cs:399` | m6-plan-history.md (named) |
| `m4-journey-den-graph` | 1 | `tests/Lifestone.Client.Tests/Session/Journey/J5bJourneyPlannerTests.cs:140` | m6-plan-history.md (named) |
| `m4-journey-ground-height` | 1 | `src/Lifestone.Client/Session/Scenarios/Journey/JourneyScenario.cs:572` | item 4 |
| `m4-p5b-build-character` | 2 | `src/Lifestone.Client/Session/Scenarios/Journey/BuildStations.cs:65` | m6-plan-history.md (named) |
| `m4-p5b-build-dats` | 1 | `src/Lifestone.Client/Session/Scenarios/Journey/BuildStations.cs:57` | m6-plan-history.md (named) |
| `m4-vendor-food-unsellable` | 1 | `src/Lifestone.Client/Session/Scenarios/Journey/ShopStations.cs:621` | m6-plan-history.md (named) |
| `m5-create-overlap` | 8 | `src/Lifestone.Client/Movement/OfflineWalker.cs:190` | M7 |
| `m5-godot-body-position` | 4 | `src/Lifestone.Client/Session/Scenarios/Journey/HeadlessJourneyRunnerHost.cs:38` | m6-plan-history.md (named) |
| `m5-hero-ring-diamond` | 1 | `src/Lifestone.Client/Session/Scenarios/Journey/JourneyStations.cs:812` | item 0's sweep |
| `m5-learn-spell-data` | 1 | `src/Lifestone.Client/Session/Scenarios/Journey/ResupplyStation.Learn.cs:926` | item 1 |
| `m5-learn-vendor` | 1 | `src/Lifestone.Client/Session/Scenarios/Journey/ResupplyStation.Learn.cs:393` | item 1 |
| `m5-lifestone-point-other-towns` | 3 | `src/Lifestone.Client/Session/Scenarios/Journey/TravelStations.cs:491` | item 4 |
| `m5-moveto-stuck` | 19 | `src/Lifestone.Client/Movement/IPlayerMovementIntents.cs:80` | item 4 |
| `m5-note-merge` | 2 | `src/Lifestone.Client/Session/Scenarios/Journey/ResupplyStation.cs:1533` | item 2 |
| `m5-platinum-stock` | 1 | `src/Lifestone.Client/Session/Scenarios/Journey/BuyTripStation.cs:280` | m6-plan-history.md (named) |
| `m5-resupply-refusal-text` | 2 | `src/Lifestone.Client/Session/Scenarios/Journey/ResupplyStation.cs:2444` | item 2 |
| `m5-vendor-unreachable` | 7 | `src/Lifestone.Client/Session/Scenarios/Journey/ResupplyStation.cs:902` | item 4 |
| `m6-abode-pit-fall` | 2 | `src/Lifestone.Client/Movement/Wayfinding/NavRunner.Jumps.cs:579` | unplaced |
| `m6-abode-pits` | 18 | `src/Lifestone.Client/Movement/Routes/CellRoutePlanner.cs:124` | m6-plan-history.md (named) |
| `m6-academy-go-point` | 2 | `src/Lifestone.Client/Session/Scenarios/Journey/AcademyStation.cs:111` | unplaced |
| `m6-academy-no-caster` | 1 | `src/Lifestone.Client/Session/Scenarios/Journey/QuestStepLeg.cs:763` | m6-plan-history.md (named) |
| `m6-academy-oil-failed` | 1 | `src/Lifestone.Client/Session/Scenarios/Journey/ResupplyStation.AcademyOil.cs:105` | unplaced |
| `m6-academy-oil-target` | 1 | `src/Lifestone.Client/Session/Scenarios/Journey/ResupplyStation.AcademyOil.cs:104` | unplaced |
| `m6-academy-war-spell` | 2 | `src/Lifestone.Client/Session/Scenarios/Journey/QuestStepLeg.Skirmish.cs:256` | m6-plan-history.md (named) |
| `m6-alabree-way-home` | 3 | `src/Lifestone.Client/Session/Travel/travel-routes.json:3642` | m6-plan-history.md (named) |
| `m6-arc-walk-tests` | 3 | `src/Lifestone.Client/Movement/Wayfinding/NavRunner.Arcs.cs:100` | unplaced |
| `m6-armour-lore-ceiling` | 1 | `src/Lifestone.Client/Session/Scenarios/Journey/ResupplyStation.ArmourSet.cs:241` | unplaced |
| `m6-armour-villa-unread` | 1 | `src/Lifestone.Client/Session/Scenarios/Journey/ResupplyStation.ArmourSet.cs:32` | unplaced |
| `m6-band-coin` | 1 | `tests/Lifestone.Client.Tests/Session/Journey/ResupplyStationTests.Notes.cs:273` | unplaced |
| `m6-behind-counter-start` | 1 | `tests/Lifestone.Client.Tests/Session/Journey/HoltburgWalkOutDatTests.cs:69` | m6-plan-history.md (named) |
| `m6-bind-tie-mana` | 4 | `src/Lifestone.Client/Session/Scenarios/Journey/TravelStations.cs:760` | m6-plan-history.md (named) |
| `m6-bodies-closed-why` | 1 | `src/Lifestone.Client/Movement/Wayfinding/NavRunner.cs:2938` | unplaced |
| `m6-bought-unseen` | 5 | `src/Lifestone.Client/Session/Scenarios/Journey/ResupplyStation.cs:64` | m6-plan-history.md (named) |
| `m6-buy-trip-note-mask` | 1 | `src/Lifestone.Client/Session/Scenarios/Journey/BuyTripStation.cs:564` | unplaced |
| `m6-buy-trip-notes` | 2 | `src/Lifestone.Client/Session/Scenarios/Journey/BuyTripStation.cs:539` | m6-plan-history.md (named) |
| `m6-buy-trip-town-network` | 3 | `src/Lifestone.Client/Session/Scenarios/Journey/BuyTripStation.cs:320` | m6-plan-history.md (named) |
| `m6-caster-line-pair` | 1 | `src/Lifestone.Client/Session/Scenarios/Journey/WarBoltPick.cs:175` | unplaced |
| `m6-cathedral-pile-way-home` | 2 | `tests/Lifestone.Client.Tests/Session/Journey/TownNetworkWalkDatTests.WayOut.cs:47` | unplaced |
| `m6-dance-spell-bar` | 2 | `src/Lifestone.Client/Session/Scenarios/Journey/RungChangeStation.Recharge.cs:646` | unplaced |
| `m6-every-spell-unreadable` | 2 | `src/Lifestone.Client/Session/Scenarios/Journey/ResupplyStation.EverySpell.cs:248` | unplaced |
| `m6-fight-back-war-spell` | 1 | `src/Lifestone.Client/Session/Scenarios/Journey/Skirmish.cs:262` | m6-plan-history.md (named) |
| `m6-fight-spec-argument` | 3 | `src/Lifestone.Client/Session/Scenarios/Journey/JourneyStations.cs:368` | m6-plan-history.md (named) |
| `m6-fighter-home` | 1 | `src/Lifestone.Client/Session/Scenarios/Journey/TravelStations.cs:58` | M7 |
| `m6-foci-refused` | 2 | `src/Lifestone.Client/Session/Scenarios/Journey/ResupplyStation.cs:2327` | m6-plan-history.md (named) |
| `m6-front-wall` | 2 | `src/Lifestone.Client/Session/Scenarios/Journey/PortalHopLeg.cs:333` | m6-plan-history.md (named) |
| `m6-gem-in-travel-file` | 3 | `src/Lifestone.Client/Session/Travel/TravelRoutes.cs:64` | m6-plan-history.md (named) |
| `m6-holtburg-upper-floor` | 3 | `src/Lifestone.Client/Movement/Wayfinding/NavTileBuilder.cs:1305` | m6-plan-history.md (named) |
| `m6-home-town-route` | 1 | `src/Lifestone.Client/Session/Scenarios/Journey/RungRoute.cs:567` | unplaced |
| `m6-ladder-routes` | 2 | `src/Lifestone.Client/Session/Travel/travel-routes.json:8` | m6-plan-history.md (named) |
| `m6-lin-shoichi-walk` | 5 | `src/Lifestone.Client/Movement/Routes/CellRoutePlanner.cs:751` | m6-plan-history.md (named) |
| `m6-line-step-indoor` | 2 | `src/Lifestone.Client/Session/Scenarios/Journey/Skirmish.Line.cs:229` | unplaced |
| `m6-live-portal-keep-off-all` | 1 | `src/Lifestone.Client/Session/Scenarios/Journey/JourneyRunLeg.cs:118` | unplaced |
| `m6-live-portal-mid-run` | 2 | `src/Lifestone.Client/Session/Scenarios/Journey/JourneyRunLeg.cs:204` | unplaced |
| `m6-npc-indoor-bodies` | 8 | `src/Lifestone.Client/Movement/Wayfinding/NavRunner.cs:2906` | m6-plan-history.md (named) |
| `m6-pack-unit-burden` | 1 | `src/Lifestone.Client/Session/Scenarios/Journey/ResupplyStation.PackRoom.cs:151` | unplaced |
| `m6-pack-unplaced` | 1 | `src/Lifestone.Client/Session/Scenarios/Journey/ResupplyStation.cs:2362` | unplaced |
| `m6-pathwarden-place` | 1 | `src/Lifestone.Client/Session/Scenarios/Journey/PathwardenStation.cs:936` | unplaced |
| `m6-pathwarden-robe-covers-feet` | 2 | `src/Lifestone.Client/Session/Scenarios/Journey/PathwardenStation.cs:110` | m6-plan-history.md (named) |
| `m6-pathwarden-stamp` | 2 | `src/Lifestone.Client/Session/Scenarios/Journey/PathwardenStation.cs:129` | unplaced |
| `m6-plate-shape` | 6 | `src/Lifestone.Client/Movement/Wayfinding/PlateKeepOff.cs:92` | unplaced |
| `m6-portal-front-facing` | 2 | `src/Lifestone.Client/Session/Scenarios/Journey/PortalHopLeg.cs:1364` | m6-plan-history.md (named) |
| `m6-quest-chest-key` | 2 | `src/Lifestone.Client/Session/Scenarios/Journey/QuestStation.cs:1374` | unplaced |
| `m6-quest-no-fight` | 2 | `src/Lifestone.Client/Session/Scenarios/Journey/QuestStation.cs:46` | unplaced |
| `m6-quest-timers-save-failed` | 3 | `src/Lifestone.Client/Session/Scenarios/Journey/JourneyContext.cs:903` | m6-plan-history.md (named) |
| `m6-quest-timers-unreadable` | 2 | `src/Lifestone.Client/Session/Scenarios/Journey/JourneyScenario.cs:187` | m6-plan-history.md (named) |
| `m6-ramp-step-down` | 1 | `tests/Lifestone.Client.Tests/Session/Journey/TownNetworkWalkDatTests.cs:251` | m6-plan-history.md (named) |
| `m6-recharge-move` | 1 | `src/Lifestone.Client/Session/Scenarios/Journey/RungChangeStation.Recharge.cs:569` | unplaced |
| `m6-recharge-press-seconds` | 1 | `src/Lifestone.Client/Session/Scenarios/Journey/RungChangeStation.Recharge.cs:880` | unplaced |
| `m6-recipe-skill-tables` | 2 | `src/Lifestone.Client/Session/Scenarios/Journey/QuestRun.RecipeSkill.cs:20` | unplaced |
| `m6-redoubt-way-home` | 2 | `src/Lifestone.Client/Session/Scenarios/Journey/RungRoute.cs:739` | unplaced |
| `m6-roll-mastery-rows` | 1 | `src/Lifestone.Client/Session/Scenarios/Journey/QuestRun.RecipeSkill.cs:116` | unplaced |
| `m6-room-way-out` | 5 | `src/Lifestone.Client/Movement/Wayfinding/NavPath.cs:493` | unplaced |
| `m6-run-key-settle` | 3 | `src/Lifestone.Client/Movement/Wayfinding/NavRunner.Arcs.cs:100` | unplaced |
| `m6-rung-leg-kind` | 1 | `src/Lifestone.Client/Session/Scenarios/Journey/RungChangeStation.cs:556` | m6-plan-history.md (named) |
| `m6-runner-sweep-rooms-frame` | 1 | `tests/Lifestone.Client.Tests/Session/Journey/HubFirstPlanDatTests.cs:76` | unplaced |
| `m6-scroll-components-account` | 3 | `src/Lifestone.Client/Session/Scenarios/Journey/ResupplyStation.ScrollKit.cs:59` | unplaced |
| `m6-scroll-components-short` | 7 | `src/Lifestone.Client/Session/Scenarios/Journey/ResupplyStation.ScrollKit.cs:104` | unplaced |
| `m6-scroll-components-spell` | 1 | `src/Lifestone.Client/Session/Scenarios/Journey/ResupplyStation.ScrollKit.cs:119` | unplaced |
| `m6-scroll-components-unmapped` | 1 | `src/Lifestone.Client/Session/Scenarios/Journey/ResupplyStation.ScrollKit.cs:68` | unplaced |
| `m6-scroll-components-unsettled` | 1 | `src/Lifestone.Client/Session/Scenarios/Journey/ResupplyStation.ScrollKit.cs:126` | unplaced |
| `m6-scroll-read` | 5 | `src/Lifestone.Client/Session/Scenarios/Journey/ResupplyStation.Learn.cs:281` | item 1 |
| `m6-tethana-grand-masters` | 3 | `src/Lifestone.Client/Movement/Wayfinding/NavTileBuilder.cs:821` | m6-plan-history.md (named) |
| `m6-tie-after-learn` | 1 | `src/Lifestone.Client/Session/Scenarios/Journey/ResupplyStation.Learn.cs:1048` | m6-plan-history.md (named) |
| `m6-town-sale-other-town` | 1 | `src/Lifestone.Client/Session/Scenarios/Journey/TownSale.cs:80` | unplaced |
| `m6-town-scrivener-stops` | 2 | `src/Lifestone.Client/Session/Scenarios/Journey/ResupplyStation.Learn.cs:752` | m6-plan-history.md (named) |
| `m6-trip-way-back` | 1 | `src/Lifestone.Client/Session/Scenarios/Journey/LogisticsStation.cs:313` | m6-plan-history.md (named) |
| `m6-vii-loot-rule` | 1 | `src/Lifestone.Client/Session/Scenarios/Journey/ResupplyStation.Learn.cs:281` | m6-plan.md section 9 (named) |
| `m6-walk-dance-leg` | 1 | `src/Lifestone.Client/Session/Scenarios/Journey/TravelLegDance.cs:130` | unplaced |
| `m6-way-home` | 14 | `src/Lifestone.Client/Session/Scenarios/Journey/RungRoute.cs:256` | m6-plan-history.md (named) |
| `m7-atlan-alchemy-by-play` | 1 | `src/Lifestone.Client/Session/Scenarios/Journey/QuestRun.RecipeSkill.cs:10` | unplaced |
| `m7-equip-takeoff-unappraised` | 2 | `src/Lifestone.Client/Session/Scenarios/Journey/QuestStation.cs:313` | unplaced |
| `maps-pit-need` | 1 | `src/Lifestone.Client/Movement/Wayfinding/RoomJumps.cs:15` | unplaced |
| `nav-sight-no-physics` | 2 | `src/Lifestone.Client/Movement/Wayfinding/NavRunner.cs:2271` | item 4 |
| `nav-static-footprint` | 6 | `src/Lifestone.Client/Movement/Wayfinding/NavRunner.cs:298` | item 4 |
| `nav-water-corner` | 1 | `src/Lifestone.Client/Movement/Wayfinding/HeadlessStreamer.cs:551` | item 4 |
| `outfit-search-failed` | 1 | `src/Lifestone.Client/Session/Scenarios/Journey/ResupplyStation.ArmourSet.cs:160` | unplaced |
| `physics-landing-velocity` | 3 | `src/Lifestone.Client/Movement/PlayerMovementController.cs:636` | unplaced |
| `physics-thin-doorway` | 2 | `src/Lifestone.Client/Movement/PlayerMovementController.cs:657` | unplaced |
| `pilot-doors` | 1 | `tests/Lifestone.Client.Tests/Session/Journey/BrighteyesWalkDatTests.cs:154` | unplaced |
| `pilot-fault` | 1 | `src/Lifestone.Client/Movement/Wayfinding/NavRunner.Pilot.cs:447` | unplaced |
| `pilot-jump-host` | 1 | `src/Lifestone.Client/Movement/Wayfinding/NavRunner.Legs.cs:118` | unplaced |
| `pilot-object-goals` | 1 | `src/Lifestone.Client/Movement/Wayfinding/NavRunner.Pilot.cs:634` | unplaced |
| `pilot-stall-finish` | 1 | `tests/Lifestone.Client.Tests/Movement/Wayfinding/GhostPilotLiveDatTests.cs:100` | unplaced |
| `placement-cell-edge` | 6 | `src/Lifestone.Client/Movement/Wayfinding/PhysicsOracle.cs:76` | item 4 |
| `quest-skill-tables` | 3 | `src/Lifestone.Client/Session/Scenarios/Journey/QuestRun.Downgrade.cs:53` | unplaced |
| `renald-stand` | 4 | `src/Lifestone.Client/Session/Scenarios/Journey/ShopStations.cs:61` | item 4 |
| `room-steps` | 29 | `src/Lifestone.Client/Movement/Routes/CellRoutePlanner.cs:661` | item 4 |
| `route-leg-kind` | 1 | `src/Lifestone.Client/Movement/Wayfinding/PilotLegs.cs:626` | unplaced |
| `temple-herb-line` | 1 | `src/Lifestone.Client/Session/Scenarios/Journey/QuestRun.Downgrade.cs:220` | unplaced |
| `temple-resume-sanctum` | 1 | `src/Lifestone.Client/Session/Scenarios/Journey/QuestRun.Downgrade.cs:143` | unplaced |
| `temple-route` | 2 | `src/Lifestone.Client/Session/Scenarios/Journey/QuestRun.Downgrade.cs:115` | unplaced |
| `thinking-fight-route-plan` | 1 | `src/Lifestone.Client/Movement/Wayfinding/NavRunner.cs:149` | unplaced |
| `thinking-not-started` | 2 | `src/Lifestone.Client/Movement/Wayfinding/NavRunner.cs:1284` | unplaced |
| `travel-bitmask-gates` | 1 | `src/Lifestone.Client/Session/Travel/TravelRoutes.cs:735` | unplaced |
| `villa-blackmire-portal-ground` | 2 | `tests/Lifestone.Client.Tests/Session/Journey/FacilityHubWalkDatTests.cs:112` | unplaced |

### World, render and retail UI (380 names)

| TODO name | Tags | First place | Placed by the plan |
|---|---|---|---|
| `allegiance-strings` | 2 | `src/Lifestone.Client/RetailUi/Panels/GameAllegianceTab.cs:860` | unplaced |
| `allegiance-talk-focus` | 2 | `src/Lifestone.Client/RetailUi/Panels/GameAllegianceTab.cs:822` | unplaced |
| `arrival-canvas-source` | 1 | `src/Lifestone.Game/scripts/RetailUi/CanvasWarmUp.cs:14` | unplaced |
| `arrival-pipelines` | 5 | `src/Lifestone.Game/scripts/RetailUi/CanvasWarmUp.cs:9` | unplaced |
| `arrival-warmup` | 2 | `src/Lifestone.Game/scripts/World/ServerObjects/ServerObjectsWarmUp.cs:70` | m6-plan-history.md (named) |
| `avatars` | 28 | `src/Lifestone.Client/Avatars/AvatarSet.cs:986` | unplaced |
| `avatars-listener-camera` | 4 | `src/Lifestone.Client/Avatars/AvatarListener.cs:11` | unplaced |
| `barber-body-style` | 2 | `src/Lifestone.Client/RetailUi/Panels/GameBarberWindow.cs:838` | unplaced |
| `barber-hair-lookup-null` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameBarberWindow.cs:373` | unplaced |
| `barber-layout` | 4 | `src/Lifestone.Client/RetailUi/Panels/GameBarberWindow.cs:240` | unplaced |
| `barber-local-effects` | 1 | `tests/Lifestone.Client.Tests/RetailUi/Panels/GameBarberWindowTests.cs:271` | unplaced |
| `barber-no-chargen` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameBarberWindow.cs:264` | unplaced |
| `barber-no-view` | 4 | `src/Lifestone.Client/RetailUi/Panels/GameBarberWindow.cs:392` | unplaced |
| `barber-no-world` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameBarberWindow.cs:829` | unplaced |
| `barber-player-motion-table` | 3 | `src/Lifestone.Client/Avatars/AvatarSet.cs:1239` | unplaced |
| `barber-player-unknown` | 3 | `src/Lifestone.Client/RetailUi/Panels/GameBarberWindow.cs:271` | unplaced |
| `barber-skin-miss` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameBarberWindow.cs:385` | unplaced |
| `barber-view-pose` | 1 | `tests/Lifestone.Client.Tests/RetailUi/Panels/GameBarberWindowTests.cs:162` | unplaced |
| `barber-zorder` | 4 | `src/Lifestone.Client/RetailUi/Panels/GameBarberWindow.cs:44` | unplaced |
| `book-layout` | 4 | `src/Lifestone.Client/RetailUi/Panels/GameBookPage.cs:137` | unplaced |
| `book-no-object` | 2 | `src/Lifestone.Client/RetailUi/Panels/GameBookPage.cs:685` | unplaced |
| `book-range-cell0-origin` | 3 | `src/Lifestone.Client/RetailUi/Panels/GameBookPage.cs:713` | unplaced |
| `book-range-no-position` | 1 | `tests/Lifestone.Client.Tests/RetailUi/Panels/GameBookPageTests.cs:478` | unplaced |
| `cam-fov-resize` | 1 | `src/Lifestone.Game/scripts/Main.cs:324` | m6-plan-history.md (named) |
| `cam-fov-resize-tunnel` | 1 | `src/Lifestone.Game/scripts/Main.cs:310` | M7 |
| `chat-language-filter-notices` | 1 | `src/Lifestone.Client/RetailUi/Chat/GameChat.cs:485` | unplaced |
| `chat-opacity-surface` | 1 | `src/Lifestone.Client/RetailUi/Chat/GameChatWindow.Fade.cs:141` | unplaced |
| `chat-options-option-info` | 2 | `src/Lifestone.Client/RetailUi/Options/UiChatOptionsPage.cs:184` | unplaced |
| `chat-pose-table-layout` | 5 | `src/Lifestone.Data/Ui/ChatPoseTableData.cs:111` | unplaced |
| `chess-begin-game-hook` | 2 | `src/Lifestone.Client/RetailUi/Panels/GamePanels.S24.cs:39` | unplaced |
| `chess-checkmate-no-gameover` | 5 | `src/Lifestone.Client/RetailUi/Panels/GameMiniGamePage.cs:546` | unplaced |
| `chess-exit-game-mode` | 5 | `src/Lifestone.Client/RetailUi/Panels/GameMiniGamePage.cs:552` | unplaced |
| `chess-indicator` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameMiniGamePage.cs:143` | unplaced |
| `chess-layout` | 2 | `src/Lifestone.Client/RetailUi/Panels/ChessBoardGrid.cs:76` | unplaced |
| `chess-move-disagreement` | 2 | `src/Lifestone.Client/RetailUi/Panels/ChessBoardGrid.cs:248` | unplaced |
| `chess-move-kind` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameMiniGamePage.cs:449` | unplaced |
| `chess-piece-icons` | 1 | `src/Lifestone.Client/RetailUi/Panels/ChessBoardGrid.cs:326` | unplaced |
| `chess-standin-opponent` | 4 | `src/Lifestone.Client/Play/PanelFramesPlan.cs:203` | unplaced |
| `config-display-modes` | 1 | `tests/Lifestone.Client.Tests/RetailUi/Options/GameConfigTabTests.cs:206` | unplaced |
| `config-option-strings` | 4 | `src/Lifestone.Client/RetailUi/Options/UiOption.cs:136` | unplaced |
| `config-page-missing` | 6 | `src/Lifestone.Client/RetailUi/Options/GameChatOptionsTab.cs:44` | unplaced |
| `dats` | 1 | `src/Lifestone.Data/Dat/EnumIdMaps.cs:165` | unplaced |
| `examine-augmentation-cost` | 1 | `tests/Lifestone.Client.Tests/RetailUi/Panels/GameExaminePanelPropertiesTests.cs:133` | unplaced |
| `examine-view-particle-light` | 1 | `src/Lifestone.Game/scripts/RetailUi/CharGenViewportBinder.cs:427` | unplaced |
| `fellowship-talk-focus` | 2 | `src/Lifestone.Client/RetailUi/Panels/GameFellowshipTab.cs:1103` | unplaced |
| `fellowship-xp-table` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameFellowshipTab.cs:973` | unplaced |
| `framerate-degrade` | 1 | `src/Lifestone.Client/RetailUi/Screens/GameFramerateDisplay.cs:150` | unplaced |
| `g4-chat-focus-row` | 1 | `src/Lifestone.Client/RetailUi/Chat/GameChat.cs:79` | unplaced |
| `g4-chat-format` | 1 | `src/Lifestone.Client/RetailUi/Chat/ChatTextTypes.cs:140` | unplaced |
| `g4-chat-help` | 7 | `src/Lifestone.Client/RetailUi/Chat/ChatCommands.Character.cs:375` | unplaced |
| `g4-chat-indicator` | 1 | `src/Lifestone.Client/RetailUi/Chat/GameChatWindow.cs:126` | m6-plan-history.md (named) |
| `g4-chat-strings` | 3 | `src/Lifestone.Client/RetailUi/Chat/GameChat.cs:1162` | m6-plan-history.md (named) |
| `g4-erase-exe` | 2 | `src/Lifestone.Client/RetailUi/Chat/GameSpewBox.cs:63` | unplaced |
| `g4-indicators-gameplay` | 1 | `src/Lifestone.Client/RetailUi/Indicators/GameIndicators.cs:160` | unplaced |
| `g4-indicators-link` | 1 | `src/Lifestone.Client/RetailUi/Indicators/GameIndicators.cs:68` | m6-plan-history.md (named) |
| `g4-link-nodrop` | 1 | `src/Lifestone.Client/RetailUi/Indicators/GameIndicators.cs:136` | unplaced |
| `g4-panel-page` | 15 | `src/Lifestone.Client/RetailUi/Panels/GameAbusePage.cs:63` | m6-plan-history.md (named) |
| `g4-radar-class` | 2 | `src/Lifestone.Client/RetailUi/Panels/GamePanels.S18.cs:38` | m6-plan-history.md (named) |
| `g4-radar-creature-slot` | 1 | `src/Lifestone.Client/RetailUi/Radar/RadarRules.cs:181` | unplaced |
| `g4-shell` | 1 | `src/Lifestone.Client/RetailUi/Screens/GamePlayScreen.cs:478` | unplaced |
| `g4-shell-paint` | 1 | `src/Lifestone.Client/RetailUi/Screens/GamePlayScreen.cs:676` | unplaced |
| `g4-smartbox-viewport` | 1 | `src/Lifestone.Client/RetailUi/Screens/GamePlayScreen.cs:33` | unplaced |
| `g4-spew-ghost` | 2 | `src/Lifestone.Client/RetailUi/Chat/GameSpewBox.cs:62` | unplaced |
| `g4-tunnel-hole` | 1 | `src/Lifestone.Game/scripts/PortalSpace/PortalTunnelViewportSource.cs:10` | unplaced |
| `g4-vitals-place` | 1 | `src/Lifestone.Client/RetailUi/Screens/GameVitals.cs:191` | unplaced |
| `g5-first-person-fade` | 1 | `src/Lifestone.Game/scripts/Player/FirstPersonView.cs:16` | unplaced |
| `g5-held-item-interpolation` | 2 | `src/Lifestone.Game/scripts/Player/FirstPersonView.cs:17` | unplaced |
| `g5-translucency` | 2 | `src/Lifestone.Game/scripts/Player/PlayerView.cs:39` | unplaced |
| `g5-translucency-twin` | 9 | `src/Lifestone.Game/scripts/Player/PlayerView.cs:94` | unplaced |
| `g5b-attackable` | 1 | `src/Lifestone.Client/RetailUi/Selection/SelectionRules.cs:19` | unplaced |
| `g5b-heading` | 1 | `src/Lifestone.Client/RetailUi/Selection/VividTargetMath.cs:152` | unplaced |
| `g5b-item-mana` | 1 | `src/Lifestone.Client/RetailUi/Selection/GameSelection.cs:28` | unplaced |
| `g5b-stack` | 2 | `src/Lifestone.Client/RetailUi/Selection/GameSelection.cs:125` | unplaced |
| `g5b-unknown` | 2 | `src/Lifestone.Client/RetailUi/Selection/GameSelection.cs:228` | unplaced |
| `g5b-vti-ignore` | 1 | `src/Lifestone.Client/RetailUi/Selection/SelectionRules.cs:30` | unplaced |
| `g6-busy-cursor-image` | 1 | `tests/Lifestone.Client.Tests/RetailUi/Shell/GameShellG6Tests.cs:116` | unplaced |
| `g6-character-info-augmentations` | 1 | `tests/Lifestone.Client.Tests/RetailUi/Shell/GameShellG6Tests.cs:161` | unplaced |
| `g6-character-info-strings` | 3 | `src/Lifestone.Client/RetailUi/Panels/GameCharacterInfo.cs:122` | m6-plan-history.md (named) |
| `g6-confirm-social` | 3 | `src/Lifestone.Client/RetailUi/Dialogs/ServerConfirmation.cs:26` | unplaced |
| `g6-exit-game-confirm` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameLogout.cs:57` | unplaced |
| `g6-layout-smartbox` | 2 | `src/Lifestone.Client/RetailUi/Core/ScreenLayoutStore.cs:64` | unplaced |
| `g6-layout-store` | 3 | `src/Lifestone.Client/RetailUi/Chat/GameChat.cs:944` | unplaced |
| `g6-logoff-midair` | 1 | `tests/Lifestone.Client.Tests/RetailUi/Shell/GameShellG6Tests.cs:441` | unplaced |
| `g6-logout-string` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameLogout.cs:79` | m6-plan-history.md (named) |
| `g6-option-effects` | 7 | `src/Lifestone.Client/RetailUi/Options/GameOptions.cs:19` | M7 |
| `g6-options-buttons` | 2 | `src/Lifestone.Client/RetailUi/Options/GameplayOptionsButtons.cs:14` | unplaced |
| `g6-options-page` | 2 | `src/Lifestone.Client/RetailUi/Options/GameOptionsPanel.cs:317` | m6-plan-history.md (named) |
| `g7-hotkeys-unbound` | 1 | `src/Lifestone.Client/RetailUi/Lifestone/LifestoneHotkeys.cs:127` | m6-plan-history.md (named) |
| `g7-inspector-layout` | 6 | `src/Lifestone.Client/RetailUi/Lifestone/AutomationInspector.cs:29` | unplaced |
| `g7-inspector-unwired` | 4 | `src/Lifestone.Client/RetailUi/Lifestone/LifestoneHotkeys.cs:19` | unplaced |
| `g7-layouts` | 4 | `src/Lifestone.Data/Ui/LifestoneLayoutFiles.cs:21` | unplaced |
| `g7-tools-hotkey` | 1 | `src/Lifestone.Client/RetailUi/Lifestone/LifestoneHotkeys.cs:167` | m6-plan-history.md (named) |
| `g7-tools-layout` | 5 | `src/Lifestone.Client/RetailUi/Lifestone/ToolsPanel.cs:207` | m6-plan-history.md (named) |
| `g7-where-client-body` | 7 | `src/Lifestone.Client/RetailUi/Lifestone/ToolsModel.cs:73` | unplaced |
| `gameplay-staged-notice-flake` | 1 | `tests/Lifestone.Client.Tests/RetailUi/Screens/GamePlayScreenTests.cs:74` | unplaced |
| `hero-creature-flicker` | 5 | `src/Lifestone.Client/Avatars/AvatarJumpWatch.cs:42` | unplaced |
| `hud-fit` | 1 | `src/Lifestone.Client/RetailUi/Lifestone/AutopilotHud.cs:307` | unplaced |
| `hud-hotkey` | 1 | `src/Lifestone.Client/RetailUi/Lifestone/LifestoneHotkeys.cs:208` | unplaced |
| `hud-layout` | 3 | `src/Lifestone.Client/RetailUi/Lifestone/AutopilotHud.cs:239` | unplaced |
| `m3-aetheria` | 1 | `src/Lifestone.Client/RetailUi/Panels/GamePaperDoll.cs:47` | unplaced |
| `m3-attribute-heritage` | 1 | `tests/Lifestone.Client.Tests/RetailUi/Shell/StatHeaderAndTooltipTests.cs:153` | unplaced |
| `m3-attributes-layout` | 2 | `src/Lifestone.Client/RetailUi/Panels/GameAttributesTab.cs:250` | unplaced |
| `m3-attributes-strings` | 4 | `src/Lifestone.Client/RetailUi/Panels/GameAttributesTab.cs:670` | unplaced |
| `m3-bolt-cell-tracking` | 4 | `src/Lifestone.Client/Avatars/AvatarSet.cs:887` | unplaced |
| `m3-bolt-warm-up` | 2 | `src/Lifestone.Game/scripts/World/ServerObjects/ProjectileWarmUp.cs:144` | unplaced |
| `m3-cast-compat` | 2 | `src/Lifestone.Client/RetailUi/Panels/GameSpellcastingPanel.cs:47` | unplaced |
| `m3-cast-components` | 2 | `src/Lifestone.Client/RetailUi/Panels/GameSpellcastingPanel.cs:46` | unplaced |
| `m3-cast-selection-missing` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameSpellcastingPanel.cs:1090` | unplaced |
| `m3-cast-unknown-spell` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameSpellcastingPanel.cs:389` | M7 |
| `m3-cast-untargeted` | 2 | `src/Lifestone.Client/RetailUi/Panels/GameSpellcastingPanel.cs:45` | unplaced |
| `m3-character-titles` | 3 | `tests/Lifestone.Client.Tests/RetailUi/Panels/GameAttributesTabTests.cs:133` | unplaced |
| `m3-combat-default-mode-missing` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameCombatPanel.cs:32` | m6-plan-history.md (named) |
| `m3-combat-mode-word` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameCombatPanel.cs:210` | unplaced |
| `m3-combat-pending-mode` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameCombatPanel.cs:172` | unplaced |
| `m3-combat-use-absent` | 3 | `src/Lifestone.Client/RetailUi/Panels/GameCombatPanel.cs:24` | unplaced |
| `m3-combat-window-missing` | 3 | `src/Lifestone.Client/RetailUi/Panels/GamePanels.C1.cs:43` | unplaced |
| `m3-component-category` | 3 | `src/Lifestone.Client/RetailUi/Panels/GameComponentsPage.cs:43` | unplaced |
| `m3-component-icon` | 6 | `src/Lifestone.Client/RetailUi/Panels/GameComponentsPage.cs:44` | unplaced |
| `m3-component-strings` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameComponentsPage.cs:591` | unplaced |
| `m3-component-zero-rows` | 2 | `src/Lifestone.Client/RetailUi/Panels/GameComponentsPage.cs:44` | unplaced |
| `m3-components-page` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameComponentsPage.cs:185` | unplaced |
| `m3-components-template` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameComponentsPage.cs:264` | unplaced |
| `m3-dynamic-light-sources` | 1 | `src/Lifestone.Client/Avatars/AvatarSet.cs:1542` | unplaced |
| `m3-dynamic-lights-outdoors` | 1 | `src/Lifestone.Game/scripts/Player/PlayerView.cs:227` | M7 |
| `m3-effects-page-missing` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameEffectsPage.cs:86` | unplaced |
| `m3-effects-spell-table` | 5 | `src/Lifestone.Client/RetailUi/Indicators/GameIndicators.cs:203` | unplaced |
| `m3-effects-strings` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameEffectsPage.cs:450` | unplaced |
| `m3-inventory-page` | 2 | `src/Lifestone.Client/RetailUi/Panels/GameInventoryPage.cs:185` | unplaced |
| `m3-itemlist-template` | 1 | `src/Lifestone.Client/RetailUi/Widgets/UiItemList.cs:700` | unplaced |
| `m3-itemlist-use` | 1 | `src/Lifestone.Client/RetailUi/Widgets/UiItemList.cs:31` | M7 |
| `m3-melee-attack` | 2 | `src/Lifestone.Client/RetailUi/Panels/GameCombatPanel.cs:561` | unplaced |
| `m3-paperdoll` | 3 | `src/Lifestone.Client/RetailUi/Panels/GamePaperDoll.FigureDrag.cs:79` | unplaced |
| `m3-paperdoll-clickmap` | 2 | `src/Lifestone.Client/RetailUi/Panels/GamePaperDoll.ClickMap.cs:21` | M7 |
| `m3-paperdoll-figure` | 4 | `src/Lifestone.Client/RetailUi/Panels/GamePaperDoll.cs:43` | unplaced |
| `m3-paperdoll-figure-data` | 1 | `src/Lifestone.Client/RetailUi/Panels/PaperDollFigure.cs:253` | unplaced |
| `m3-paperdoll-part-lighting` | 2 | `src/Lifestone.Client/RetailUi/Panels/GamePaperDoll.Selection.cs:7` | unplaced |
| `m3-paperdoll-scale` | 1 | `src/Lifestone.Client/RetailUi/Panels/PaperDollFigure.cs:28` | unplaced |
| `m3-paperdoll-tooltips` | 2 | `src/Lifestone.Client/RetailUi/Panels/GamePaperDoll.Tooltips.cs:9` | M7 |
| `m3-pk-status` | 1 | `tests/Lifestone.Client.Tests/RetailUi/Shell/StatHeaderAndTooltipTests.cs:153` | unplaced |
| `m3-portal-space-flag` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameCombatPanel.cs:181` | unplaced |
| `m3-powerbar-strings` | 1 | `src/Lifestone.Client/RetailUi/Panels/GamePowerBar.cs:221` | unplaced |
| `m3-powerbar-window-missing` | 1 | `src/Lifestone.Client/RetailUi/Panels/GamePanels.C1.cs:52` | unplaced |
| `m3-quantity-source` | 5 | `src/Lifestone.Client/RetailUi/Panels/GameVendorPanel.cs:1159` | unplaced |
| `m3-selected-object` | 5 | `src/Lifestone.Client/RetailUi/Panels/GameStackWiring.cs:19` | unplaced |
| `m3-setup-multi-light` | 1 | `src/Lifestone.Client/Avatars/AvatarSet.cs:1514` | unplaced |
| `m3-showcase-lights` | 2 | `src/Lifestone.Game/scripts/SpellViewer/ShowcaseDirector.cs:79` | unplaced |
| `m3-skill-strings` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameSkillsTab.cs:660` | unplaced |
| `m3-skill-tooltips` | 1 | `tests/Lifestone.Client.Tests/RetailUi/Shell/StatHeaderAndTooltipTests.cs:120` | unplaced |
| `m3-skills-tab-missing` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameSkillsTab.cs:118` | unplaced |
| `m3-spellbook-first-paint` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameSpellbookPage.cs:411` | unplaced |
| `m3-spellbook-page` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameSpellbookPage.cs:214` | unplaced |
| `m3-spellbook-unknown-spell` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameSpellbookPage.cs:384` | unplaced |
| `m3-spellcast-endowment` | 2 | `src/Lifestone.Client/RetailUi/Panels/GameSpellcastingPanel.cs:49` | unplaced |
| `m3-spellcast-list-missing` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameSpellcastingPanel.cs:314` | unplaced |
| `m3-spellcast-selection-notice` | 2 | `src/Lifestone.Client/RetailUi/Panels/GameSpellcastingPanel.cs:48` | unplaced |
| `m3-spellcast-unknown-spell` | 4 | `src/Lifestone.Client/RetailUi/Panels/GameSpellcastingPanel.cs:35` | unplaced |
| `m3-spellcast-window-missing` | 1 | `src/Lifestone.Client/RetailUi/Panels/GamePanels.C2.cs:32` | unplaced |
| `m3-stat-header` | 2 | `tests/Lifestone.Client.Tests/RetailUi/Shell/GameSkillsTabTests.cs:161` | unplaced |
| `m3-stat-tables` | 6 | `src/Lifestone.Client/RetailUi/Panels/GameAttributesTab.cs:346` | unplaced |
| `m3-use-from-pack` | 2 | `src/Lifestone.Client/RetailUi/Panels/GameInventoryPage.cs:17` | M7 |
| `m3-vitae-page-missing` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameVitaePage.cs:60` | unplaced |
| `m3-vitae-strings` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameVitaePage.cs:195` | unplaced |
| `m3-wield-held-rule-bit` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameInventoryPage.cs:807` | unplaced |
| `m4-attack-done-cancel` | 2 | `src/Lifestone.Client/RetailUi/Panels/AttackPowerDriver.cs:35` | unplaced |
| `m4-click-without-press` | 2 | `src/Lifestone.Client/RetailUi/Panels/AttackPowerDriver.cs:252` | M7 |
| `m4-container-window-missing` | 2 | `src/Lifestone.Client/RetailUi/Panels/GameContainerPanel.cs:380` | m6-plan-history.md (named) |
| `m4-container-window-subcontainers` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameContainerPanel.cs:385` | M7 |
| `m4-container-window-subcontainers-title` | 3 | `src/Lifestone.Client/RetailUi/Panels/GameContainerPanel.cs:27` | unplaced |
| `m4-container-window-title-missing` | 2 | `src/Lifestone.Client/RetailUi/Panels/GameContainerPanel.cs:723` | m6-plan-history.md (named) |
| `m4-drag-placement` | 2 | `tests/Lifestone.Client.Tests/RetailUi/Panels/GameDragTests.cs:713` | M7 |
| `m4-drag-wield-from-container` | 4 | `src/Lifestone.Client/RetailUi/Panels/GamePaperDoll.ClickMap.cs:318` | M7 |
| `m4-drag-world-viewport` | 1 | `src/Lifestone.Client/RetailUi/Panels/GamePanels.D2.cs:36` | M7 |
| `m4-env-panel-windows` | 2 | `src/Lifestone.Client/RetailUi/Panels/UiFloatyEnvPanel.cs:18` | M7 |
| `m4-examine-creature-lines` | 1 | `src/Lifestone.Client/RetailUi/Panels/ExamineCreatureLines.cs:96` | unplaced |
| `m4-examine-creature-view` | 4 | `src/Lifestone.Client/RetailUi/Panels/GameExaminePanel.View.cs:45` | unplaced |
| `m4-examine-damage-range` | 1 | `tests/Lifestone.Client.Tests/RetailUi/Panels/GameExaminePanelTests.cs:106` | unplaced |
| `m4-examine-enchantments` | 2 | `src/Lifestone.Client/RetailUi/Panels/GameExaminePanel.cs:57` | unplaced |
| `m4-examine-failed-roll-text` | 1 | `tests/Lifestone.Client.Tests/RetailUi/Panels/GameExaminePanelTests.cs:155` | unplaced |
| `m4-examine-icon` | 3 | `src/Lifestone.Client/RetailUi/Panels/GameExaminePanel.cs:93` | unplaced |
| `m4-examine-ratings` | 2 | `src/Lifestone.Client/RetailUi/Panels/ExamineRatingLines.cs:25` | unplaced |
| `m4-examine-skill-names` | 2 | `src/Lifestone.Client/RetailUi/Panels/GameExaminePanel.Properties.cs:611` | unplaced |
| `m4-examine-window-missing` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameExaminePanel.cs:171` | unplaced |
| `m4-examine-words` | 2 | `src/Lifestone.Client/RetailUi/Panels/GameExaminePanel.cs:55` | unplaced |
| `m4-floaty-stack-retail` | 6 | `src/Lifestone.Client/RetailUi/Panels/GameCombatPanel.cs:231` | M7 |
| `m4-itemlist-examine` | 5 | `src/Lifestone.Client/RetailUi/Panels/GameContainerPanel.cs:348` | unplaced |
| `m4-paperdoll-figure-click` | 3 | `src/Lifestone.Client/RetailUi/Panels/GamePaperDoll.ClickMap.cs:296` | unplaced |
| `m4-paperdoll-figure-select` | 2 | `src/Lifestone.Client/RetailUi/Panels/GamePaperDoll.ClickMap.cs:159` | M7 |
| `m4-post-window-gc-log` | 1 | `src/Lifestone.Client/RetailUi/Screens/GamePlayScreen.cs:275` | unplaced |
| `m4-ready-position` | 1 | `src/Lifestone.Client/RetailUi/Panels/AttackPowerDriver.cs:48` | unplaced |
| `m4-retail-container-window` | 7 | `src/Lifestone.Client/RetailUi/Panels/GameContainerPanel.cs:12` | M7 |
| `m4-retail-itemlist-use` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameInventoryPage.cs:39` | M7 |
| `m4-shortcut-coin-test` | 1 | `src/Lifestone.Client/RetailUi/Toolbar/GameHotbar.cs:91` | unplaced |
| `m4-shortcut-cooldown-source` | 2 | `src/Lifestone.Client/RetailUi/Toolbar/GameHotbar.cs:45` | unplaced |
| `m4-shortcut-list-missing` | 1 | `src/Lifestone.Client/RetailUi/Toolbar/GameHotbar.cs:127` | unplaced |
| `m4-shortcut-missing-icon` | 2 | `src/Lifestone.Client/RetailUi/Toolbar/GameHotbar.cs:27` | unplaced |
| `m4-shortcut-pickup` | 4 | `src/Lifestone.Client/RetailUi/Toolbar/GameHotbar.cs:52` | unplaced |
| `m4-standin-appraise-tables` | 6 | `src/Lifestone.Client/Play/PanelFramesPlan.cs:164` | unplaced |
| `m4-standin-chest` | 13 | `src/Lifestone.Client/Play/PanelFramesPlan.cs:103` | unplaced |
| `m4-standin-corpse-contents` | 13 | `src/Lifestone.Client/Play/PanelFramesPlan.cs:91` | unplaced |
| `m4-standin-side-pack-item` | 5 | `src/Lifestone.Client/Play/PanelFramesPlan.cs:85` | unplaced |
| `m4-standin-vendor-model` | 10 | `src/Lifestone.Client/Play/PanelFramesPlan.cs:158` | unplaced |
| `m4-standin-vendor-stock` | 8 | `src/Lifestone.Client/Play/PanelFramesPlan.cs:158` | unplaced |
| `m4-throwaway-teleport-frame` | 13 | `src/Lifestone.Client/RetailUi/Screens/GamePlayScreen.cs:197` | unplaced |
| `m4-vendor-chat-lines` | 2 | `src/Lifestone.Client/RetailUi/Panels/GameVendorPanel.cs:84` | unplaced |
| `m4-vendor-close-rule` | 8 | `src/Lifestone.Client/RetailUi/Panels/GameBookPage.cs:25` | M7 |
| `m4-vendor-magic-rule` | 3 | `src/Lifestone.Client/RetailUi/Panels/GameVendorPanel.cs:31` | unplaced |
| `m4-vendor-out-of-stock-text` | 3 | `src/Lifestone.Client/RetailUi/Panels/GameVendorPanel.cs:84` | unplaced |
| `m4-vendor-pack-space` | 2 | `src/Lifestone.Client/RetailUi/Panels/GameVendorPanel.cs:83` | unplaced |
| `m4-vendor-title` | 5 | `src/Lifestone.Client/RetailUi/Panels/GameVendorPanel.cs:60` | unplaced |
| `m4-vendor-type-filter` | 1 | `tests/Lifestone.Client.Tests/RetailUi/Panels/GameVendorPanelTests.Gaps.cs:70` | unplaced |
| `m4-vendor-window-missing` | 5 | `src/Lifestone.Client/RetailUi/Chat/ChatCommands.Character.cs:309` | M7 |
| `m5-6-abort-no-unverified` | 2 | `src/Lifestone.Client/RetailUi/Dialogs/ServerConfirmation.cs:138` | item 5 |
| `m5-6-afk-message-only` | 2 | `src/Lifestone.Client/RetailUi/Chat/ChatCommands.cs:406` | M7 |
| `m5-6-layout-resize-msg14` | 1 | `src/Lifestone.Client/RetailUi/Screens/GamePlayScreen.cs:882` | M7 |
| `m5-6-retell-empty-text` | 1 | `src/Lifestone.Client/RetailUi/Chat/ChatCommands.cs:356` | M7 |
| `m5-6-standin-key` | 3 | `src/Lifestone.Client/Play/PanelFramesPlan.cs:125` | M7 (standing rule) |
| `m5-8-component-null-color` | 2 | `src/Lifestone.Client/RetailUi/Widgets/UiSpellIcons.cs:45` | M7 |
| `m5-8-pack-capacity-unknown` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameInventoryPage.cs:480` | item 2 |
| `m5-8-pack-open-state` | 2 | `src/Lifestone.Client/RetailUi/Panels/GameInventoryPage.cs:537` | m6-plan-history.md (named) |
| `m5-8-spell-icon-badge` | 2 | `src/Lifestone.Client/RetailUi/Widgets/UiSpellIcons.cs:49` | M7 |
| `m5-8-toolbar-radio-state` | 1 | `src/Lifestone.Client/RetailUi/Toolbar/GameToolbar.cs:190` | M7 |
| `m5-combat-keys-unattached` | 1 | `src/Lifestone.Client/RetailUi/Panels/CombatMapKeys.cs:181` | M7 |
| `m5-combat-power-key-slider` | 1 | `src/Lifestone.Client/RetailUi/Panels/CombatMapKeys.cs:161` | M7 |
| `m5-creature-held-back` | 7 | `src/Lifestone.Client/Avatars/AvatarBody.cs:1173` | m6-plan-history.md (named) |
| `m5-enum-mapper-idmap` | 4 | `src/Lifestone.Data/Dat/EnumMapperNames.cs:13` | item 0 |
| `m5-examine-activation-wording` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameExaminePanel.cs:56` | M7 |
| `m5-examine-caster-wording` | 3 | `src/Lifestone.Client/RetailUi/Panels/GameExaminePanel.cs:56` | unplaced |
| `m5-examine-creature-layout` | 2 | `src/Lifestone.Client/RetailUi/Panels/GameExaminePanel.Creature.cs:81` | unplaced |
| `m5-examine-heritage-name` | 2 | `tests/Lifestone.Client.Tests/RetailUi/Panels/GameExaminePanelTests.cs:233` | unplaced |
| `m5-examine-inscription-missing` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameExaminePanel.Inscription.cs:67` | unplaced |
| `m5-examine-name-tables` | 2 | `tests/Lifestone.Client.Tests/RetailUi/Panels/ExamineCreatureLinesTests.cs:352` | unplaced |
| `m5-examine-requirement-kind` | 1 | `tests/Lifestone.Client.Tests/RetailUi/Panels/GameExaminePanelTests.cs:223` | unplaced |
| `m5-examine-set-levels` | 2 | `src/Lifestone.Client/RetailUi/Panels/ExamineSetLines.cs:131` | unplaced |
| `m5-examine-set-table` | 2 | `src/Lifestone.Client/RetailUi/Panels/ExamineSetLines.cs:132` | unplaced |
| `m5-examine-set-unappraised` | 2 | `src/Lifestone.Client/RetailUi/Panels/ExamineSetLines.cs:139` | unplaced |
| `m5-examine-skill-limit` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameExaminePanel.cs:56` | unplaced |
| `m5-examine-spell-name` | 4 | `src/Lifestone.Client/RetailUi/Panels/ExamineSetLines.cs:137` | unplaced |
| `m5-examine-title-strings` | 1 | `tests/Lifestone.Client.Tests/RetailUi/Panels/ExamineCreatureLinesTests.cs:369` | unplaced |
| `m5-missile-transitions` | 3 | `src/Lifestone.Client/Avatars/AvatarBody.cs:179` | M7 |
| `m5-object-description-flags` | 2 | `src/Lifestone.Client/Avatars/AvatarCreate.cs:31` | m6-plan-history.md (named) |
| `m5-options-block-gameplayoptions` | 4 | `src/Lifestone.Client/RetailUi/Chat/ChatWindowSettings.cs:10` | unplaced |
| `m5-paperdoll-target-mode` | 1 | `src/Lifestone.Client/RetailUi/Panels/GamePaperDoll.ClickMap.cs:161` | M7 |
| `m5-remote-contact` | 2 | `src/Lifestone.Client/Avatars/AvatarBody.cs:194` | M7 |
| `m5-soak-godot-errors` | 3 | `src/Lifestone.Game/scripts/Diagnostics/GodotErrorLogger.cs:24` | item 11 (gate D's soak) |
| `m5-spell-drag-icon` | 2 | `src/Lifestone.Client/RetailUi/UiDrag.cs:187` | M7 |
| `m5-spellbar-drag-begin` | 2 | `src/Lifestone.Client/RetailUi/Panels/GameSpellcastingPanel.cs:66` | M7 |
| `m5-spellbar-refusal-line` | 5 | `src/Lifestone.Client/RetailUi/Panels/GameSpellcastingPanel.cs:68` | M7 |
| `m5-standin-magic-item` | 6 | `src/Lifestone.Client/Play/PanelFramesPlan.cs:305` | M7 (standing rule) |
| `m5-target-mode-use-target` | 1 | `tests/Lifestone.Client.Tests/RetailUi/Core/UiTargetModeTests.cs:148` | M7 |
| `m6-chat-task-host` | 2 | `src/Lifestone.Client/RetailUi/Chat/ChatCommands.cs:73` | m6-plan-history.md (named) |
| `m6-menu-layout` | 7 | `src/Lifestone.Client/RetailUi/Lifestone/AutomationMenu.cs:25` | m6-plan-history.md (named) |
| `m6-video-timer-birth` | 1 | `src/Lifestone.Game/scripts/Diagnostics/VideoTimer.cs:163` | unplaced |
| `map-layout` | 6 | `src/Lifestone.Client/RetailUi/Panels/GameHouseTab.cs:44` | unplaced |
| `map-town-notes` | 5 | `src/Lifestone.Client/RetailUi/Panels/GameMapPage.cs:146` | unplaced |
| `material-name` | 8 | `src/Lifestone.Client/RetailUi/Core/RetailObjectName.cs:35` | unplaced |
| `models` | 1 | `src/Lifestone.Data/Models/RetailConstructMesh.cs:165` | unplaced |
| `p2-stack-initial` | 1 | `src/Lifestone.Client/RetailUi/Selection/GameSelection.cs:94` | M7 |
| `p2-use-button-state` | 1 | `src/Lifestone.Client/RetailUi/Selection/GameSelection.cs:259` | M7 |
| `panel-layout-dump` | 6 | `tests/Lifestone.Client.Tests/RetailUi/Panels/AllegianceTabLayoutTests.cs:26` | m6-plan-history.md (named) |
| `paperdoll-figure-translucency` | 1 | `tests/Lifestone.Client.Tests/RetailUi/Panels/GamePaperDollTests.cs:1110` | unplaced |
| `paperdoll-standin-aetheria` | 4 | `src/Lifestone.Client/Play/PanelFramesPlan.cs:335` | unplaced |
| `particle-cell-static-lights` | 2 | `src/Lifestone.Game/scripts/Render/Particles/ParticleShaders.cs:56` | M7 |
| `particle-pipelines` | 1 | `src/Lifestone.Game/scripts/Render/Particles/ParticleWarmDraw.cs:79` | m6-plan-history.md (named) |
| `perf` | 1 | `src/Lifestone.Game/Lifestone.Game.csproj:24` | unplaced |
| `physics` | 27 | `src/Lifestone.Client/Avatars/ProjectileCellFollower.cs:10` | M7 |
| `q7-clothing-palettes` | 1 | `tests/Lifestone.Data.Tests/Appearance/ClothingPaletteTemplateTests.cs:5` | m6-plan-history.md (named) |
| `quest-contract-table` | 7 | `src/Lifestone.Client/RetailUi/Panels/GameContractsTab.cs:36` | unplaced |
| `quest-contract-unknown` | 3 | `src/Lifestone.Client/RetailUi/Panels/GameContractsTab.cs:35` | unplaced |
| `quest-contracts-layout` | 4 | `src/Lifestone.Client/RetailUi/Panels/GameContractsTab.cs:120` | unplaced |
| `quest-journal-codepage` | 3 | `src/Lifestone.Client/RetailUi/Panels/JournalBook.cs:107` | unplaced |
| `quest-journal-layout` | 3 | `src/Lifestone.Client/RetailUi/Panels/GameJournalTab.cs:162` | unplaced |
| `quest-journal-name` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameJournalTab.cs:308` | unplaced |
| `quest-journal-store` | 2 | `src/Lifestone.Client/RetailUi/Panels/JournalBook.cs:667` | unplaced |
| `quest-pagelist-layout` | 2 | `src/Lifestone.Client/RetailUi/Panels/GamePageListTab.cs:113` | unplaced |
| `quest-progress-format` | 2 | `src/Lifestone.Client/RetailUi/Panels/ContractLines.cs:157` | unplaced |
| `render` | 7 | `src/Lifestone.Client/Rendering/SurfaceShaderVariant.cs:171` | unplaced |
| `retailui-chargen-11-6096` | 4 | `src/Lifestone.Client/RetailUi/CharGen/CharGenNames.cs:23` | unplaced |
| `retailui-chargen-data` | 1 | `src/Lifestone.Client/RetailUi/Screens/CharGenSkillsPage.cs:424` | unplaced |
| `retailui-chargen-enter` | 1 | `tests/Lifestone.Client.Tests/RetailUi/Screens/CharGenSummaryTests.cs:548` | unplaced |
| `retailui-chargen-enter-dialog` | 3 | `src/Lifestone.Client/RetailUi/Screens/CharGenMainScreen.cs:621` | unplaced |
| `retailui-chargen-help` | 1 | `tests/Lifestone.Client.Tests/RetailUi/Screens/CharGenScreenTests.cs:245` | unplaced |
| `retailui-chargen-light` | 2 | `src/Lifestone.Game/scripts/RetailUi/CharGenViewportBinder.cs:38` | unplaced |
| `retailui-chargen-summary-data` | 3 | `src/Lifestone.Client/RetailUi/Screens/CharGenSummaryPage.cs:37` | unplaced |
| `retailui-chargen-view` | 6 | `src/Lifestone.Client/RetailUi/Panels/GameBarberWindow.cs:684` | unplaced |
| `retailui-data` | 58 | `src/Lifestone.Client/RetailUi/CharGen/Cg3DViewData.cs:57` | unplaced |
| `retailui-datapatch` | 2 | `src/Lifestone.Client/RetailUi/Screens/DataPatchScreen.cs:50` | unplaced |
| `retailui-option-info` | 2 | `src/Lifestone.Data/Ui/GameplayOptionInfo.cs:14` | unplaced |
| `retailui-reconnect` | 2 | `src/Lifestone.Client/RetailUi/Screens/DisconnectedScreen.cs:88` | unplaced |
| `retailui-runtime` | 60 | `src/Lifestone.Client/RetailUi/Core/UiClassRegistry.cs:306` | unplaced |
| `s03-gameplay-tab` | 1 | `src/Lifestone.Client/RetailUi/Panels/GamePanels.S03.cs:51` | unplaced |
| `s03-key-names` | 2 | `src/Lifestone.Client/RetailUi/Input/RetailKeyNames.cs:32` | unplaced |
| `s03-keyboard-strings` | 1 | `src/Lifestone.Client/RetailUi/Options/Keyboard/UiKeyboardPage.cs:954` | unplaced |
| `s03-keyboard-window` | 2 | `src/Lifestone.Client/RetailUi/Options/Keyboard/UiKeyboardPage.cs:343` | unplaced |
| `s03-keymap-session` | 2 | `src/Lifestone.Client/RetailUi/Options/GameplayOptionsButtons.cs:153` | unplaced |
| `s03-mouse-control-names` | 2 | `src/Lifestone.Client/RetailUi/Input/RetailKeyNames.cs:32` | unplaced |
| `s03-mouse-look-name` | 2 | `src/Lifestone.Client/RetailUi/Input/RetailKeyNames.cs:33` | unplaced |
| `s03-mouse-turning-lines` | 4 | `src/Lifestone.Client/RetailUi/Options/GameplayOptionsButtons.cs:172` | unplaced |
| `s03-support-page` | 1 | `src/Lifestone.Client/RetailUi/Options/GameplayOptionsButtons.cs:200` | unplaced |
| `s04-gameplay-options-toggle` | 2 | `src/Lifestone.Client/RetailUi/Panels/GameWorldKeys.cs:608` | unplaced |
| `s04-in-view` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameWorldKeys.cs:752` | unplaced |
| `s04-keystone-help` | 1 | `tests/Lifestone.Client.Tests/RetailUi/Panels/GameWorldKeysTests.cs:696` | unplaced |
| `s04-no-fellow-members` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameWorldKeys.cs:429` | unplaced |
| `s04-no-item-use` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameWorldKeys.cs:644` | unplaced |
| `s04-no-player-frame` | 2 | `src/Lifestone.Client/RetailUi/Panels/GameWorldKeys.cs:405` | unplaced |
| `s04-no-select-requester` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameWorldKeys.cs:813` | unplaced |
| `s04-placement-unattached` | 2 | `src/Lifestone.Client/RetailUi/Panels/GameWorldKeys.cs:86` | unplaced |
| `s04-plugin-manager` | 1 | `tests/Lifestone.Client.Tests/RetailUi/Panels/GameWorldKeysTests.cs:696` | unplaced |
| `s04-range-radii` | 1 | `tests/Lifestone.Client.Tests/RetailUi/Panels/GameWorldKeysTests.cs:714` | unplaced |
| `s04-screenshot-host` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameWorldKeys.cs:498` | unplaced |
| `s04-split-await-s10` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameWorldKeys.cs:249` | unplaced |
| `s05-chat-files` | 5 | `src/Lifestone.Client/RetailUi/Chat/GameChat.Files.cs:75` | unplaced |
| `s05-chat-options` | 1 | `tests/Lifestone.Client.Tests/RetailUi/Chat/ChatCommandsClientTests.cs:63` | unplaced |
| `s05-endurance-exe` | 2 | `src/Lifestone.Client/RetailUi/Chat/ChatCommands.Client.cs:89` | unplaced |
| `s05-focus-group-rows-s07-s08` | 2 | `src/Lifestone.Client/RetailUi/Chat/ChatTalkFocus.cs:36` | unplaced |
| `s05-framerate-display` | 4 | `src/Lifestone.Client/RetailUi/Screens/GameFramerateDisplay.cs:77` | unplaced |
| `s05-friends-s08` | 1 | `tests/Lifestone.Client.Tests/RetailUi/Panels/GameFriendsTabTests.cs:158` | unplaced |
| `s05-layout-files` | 1 | `tests/Lifestone.Client.Tests/RetailUi/Chat/ChatCommandsClientTests.cs:65` | unplaced |
| `s05-lockui-s18` | 1 | `tests/Lifestone.Client.Tests/RetailUi/Screens/GameWindowLocksTests.cs:259` | unplaced |
| `s05-render-preferences` | 1 | `tests/Lifestone.Client.Tests/RetailUi/Chat/ChatCommandsClientTests.cs:68` | unplaced |
| `s05-social-tabs` | 1 | `tests/Lifestone.Client.Tests/RetailUi/Panels/GameSquelchTabTests.cs:112` | unplaced |
| `s05-squelch-layout` | 3 | `src/Lifestone.Client/RetailUi/Panels/GameSquelchTab.cs:83` | unplaced |
| `s10-coin-enum` | 1 | `src/Lifestone.Client/RetailUi/Selection/GameStackSplit.cs:428` | unplaced |
| `s10-drag-icon-element` | 2 | `src/Lifestone.Client/RetailUi/UiDrag.cs:742` | unplaced |
| `s10-stack-box-focus` | 3 | `src/Lifestone.Client/RetailUi/Toolbar/GameHotbar.cs:189` | unplaced |
| `s15-header-name-tables` | 3 | `src/Lifestone.Client/RetailUi/Panels/GameCharacterTitlesTab.cs:278` | unplaced |
| `s15-titles-layout` | 3 | `src/Lifestone.Client/RetailUi/Panels/GameCharacterTitlesTab.cs:61` | unplaced |
| `s18-combat-tooltip-string` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameCombatPanel.cs:664` | unplaced |
| `s18-lockui-single-option` | 2 | `tests/Lifestone.Client.Tests/RetailUi/Screens/GameWindowLocksTests.cs:208` | unplaced |
| `s18-window-lock-layout` | 5 | `src/Lifestone.Client/RetailUi/Chat/ChatCommands.Character.cs:213` | unplaced |
| `s19-logoff-unplaced` | 1 | `tests/Lifestone.Client.Tests/RetailUi/Panels/EndSessionRulesTests.cs:147` | unplaced |
| `s19-popup-outside-world` | 1 | `tests/Lifestone.Client.Tests/RetailUi/Dialogs/ServerPopupHostTests.cs:46` | unplaced |
| `s21-abuse-layout` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameAbusePage.cs:43` | unplaced |
| `s21-abuse-strings` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameAbusePage.cs:233` | unplaced |
| `s21-assistance-layout` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameUrgentAssistancePage.cs:42` | unplaced |
| `s21-link-layout` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameLinkStatusPage.cs:50` | unplaced |
| `s21-link-strings` | 4 | `src/Lifestone.Client/RetailUi/Panels/GameLinkStatusPage.cs:118` | unplaced |
| `s22-floaty-powerbar-missing` | 2 | `src/Lifestone.Client/RetailUi/Panels/GameCombatPanel.cs:709` | unplaced |
| `s23-language-filter-hook` | 1 | `src/Lifestone.Client/RetailUi/Options/OptionEffectsController.cs:133` | unplaced |
| `s23-taboo-table-layout` | 5 | `src/Lifestone.Data/Ui/TabooTableData.cs:82` | unplaced |
| `s23-taboo-table-missing` | 5 | `src/Lifestone.Client/RetailUi/Chat/ChatLanguageFilter.cs:14` | unplaced |
| `s23-world-tooltip-hover` | 2 | `src/Lifestone.Client/RetailUi/Options/WorldHoverTooltip.cs:51` | unplaced |
| `salvage-add-notice-sender` | 2 | `src/Lifestone.Client/RetailUi/Panels/GameSalvagePanel.cs:57` | unplaced |
| `salvage-floaty-stack` | 2 | `src/Lifestone.Client/RetailUi/Panels/GameSalvagePanel.cs:58` | unplaced |
| `salvage-open-address` | 2 | `src/Lifestone.Client/RetailUi/Panels/GameSalvagePanel.cs:57` | unplaced |
| `salvage-squelch` | 1 | `tests/Lifestone.Client.Tests/RetailUi/Panels/GameSalvagePanelTests.cs:601` | unplaced |
| `salvage-standin-model` | 3 | `src/Lifestone.Client/Play/PanelFramesPlan.cs:248` | unplaced |
| `salvage-trade-mark-missing` | 2 | `tests/Lifestone.Client.Tests/RetailUi/Panels/GameSalvagePanelTests.cs:663` | unplaced |
| `salvage-window-missing` | 2 | `src/Lifestone.Client/RetailUi/Panels/GamePanels.S13.cs:27` | unplaced |
| `salvage-ws-tie` | 3 | `src/Lifestone.Client/RetailUi/Panels/GameSalvagePanel.cs:392` | unplaced |
| `scenery` | 1 | `src/Lifestone.Data/World/Scenery/DatSceneryDataSource.cs:179` | unplaced |
| `serverobjects-lazy-twins` | 1 | `src/Lifestone.Game/scripts/World/ServerObjects/ServerObjectMeshes.cs:227` | unplaced |
| `sky` | 1 | `src/Lifestone.Data/World/Sky/SkyTextureScroll.cs:106` | unplaced |
| `social-layout` | 12 | `src/Lifestone.Client/RetailUi/Chat/ChatCommands.Character.cs:363` | unplaced |
| `social-start-tell` | 2 | `src/Lifestone.Client/RetailUi/Chat/GameChat.cs:745` | unplaced |
| `social-strings` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameFellowshipTab.cs:1050` | unplaced |
| `social-tab-placeholder` | 4 | `src/Lifestone.Client/RetailUi/Panels/SocialTabPlaceholders.cs:11` | unplaced |
| `spell-examine-account-formula` | 3 | `src/Lifestone.Client/RetailUi/Panels/GameExaminePanel.Spell.cs:81` | unplaced |
| `spell-examine-clear-target` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameExaminePanel.Spell.cs:106` | unplaced |
| `spell-examine-component-select` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameExaminePanel.cs:366` | unplaced |
| `target-use-begin-game` | 2 | `tests/Lifestone.Client.Tests/RetailUi/Panels/GameItemUseTests.cs:666` | unplaced |
| `target-use-component-packs` | 2 | `src/Lifestone.Client/RetailUi/Panels/GameItemUse.cs:405` | unplaced |
| `target-use-place-in-backpack` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameItemUse.cs:580` | unplaced |
| `terrain` | 7 | `src/Lifestone.Data/Terrain/Blending/TerrainAtlasBuilder.cs:37` | unplaced |
| `texture-detail-level` | 1 | `src/Lifestone.Game/scripts/Preferences/PreferencesApplier.cs:218` | unplaced |
| `trade-range-no-body` | 3 | `src/Lifestone.Client/RetailUi/Panels/GameSecureTradePanel.cs:28` | unplaced |
| `trade-standin-trader` | 1 | `src/Lifestone.Client/Play/PanelFramesPlan.cs:257` | unplaced |
| `trade-total-string` | 2 | `src/Lifestone.Client/RetailUi/Panels/GameSecureTradePanel.cs:460` | unplaced |
| `trade-window-missing` | 2 | `src/Lifestone.Client/RetailUi/Panels/GamePanels.S14.cs:57` | unplaced |
| `ui-gap-standin-alt-purse` | 6 | `src/Lifestone.Client/Play/PanelFramesPlan.cs:227` | unplaced |
| `ui-movies` | 1 | `src/Lifestone.Client/RetailUi/Core/UiMediaMachine.cs:212` | unplaced |
| `ui-sound-sink` | 8 | `src/Lifestone.Client/RetailUi/Core/RetailUiSoundStats.cs:5` | unplaced |
| `villa-house-subcommands` | 1 | `src/Lifestone.Client/RetailUi/Chat/ChatCommands.House.cs:7` | unplaced |
| `villa-retail-slumlord-ghost` | 2 | `src/Lifestone.Client/RetailUi/Panels/GameSlumlordPanel.cs:34` | unplaced |
| `villa-retail-slumlord-list` | 2 | `src/Lifestone.Client/RetailUi/Panels/GameSlumlordPanel.cs:29` | unplaced |
| `villa-retail-slumlord-recv` | 4 | `src/Lifestone.Client/RetailUi/Panels/GamePanels.D1.cs:17` | unplaced |
| `villa-retail-slumlord-texts` | 2 | `src/Lifestone.Client/RetailUi/Panels/GameSlumlordPanel.cs:29` | unplaced |
| `villa-slumlord-no-model` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameSlumlordPanel.cs:230` | unplaced |
| `villa-slumlord-status-width` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameSlumlordPanel.cs:187` | unplaced |
| `villa-slumlord-title` | 1 | `src/Lifestone.Client/RetailUi/Panels/GameSlumlordPanel.cs:530` | unplaced |
| `villa-slumlord-window-missing` | 2 | `src/Lifestone.Client/RetailUi/Panels/GamePanels.D1.cs:62` | unplaced |


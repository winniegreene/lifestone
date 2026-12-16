# M6 plan: history

What left [m6-plan.md](m6-plan.md) on 2026-11-22, when the plan was cut down to the current plan only. Each part
stands under the heading it had in the plan, **with its text unchanged**; a line in italics under a heading says
what the part is and what replaced it. Nothing here is a rule: where this file and the plan differ, the plan stands.
New as-run entries are appended to section 8, and new per-item TODO blocks to section 9.1.

A decision number here is this plan's (D1-D144, m6-plan.md section 7) unless it carries another milestone's name.

## The plan's opening paragraph

*As it stood until 2026-11-22. The plan's opening paragraph and its section 6 replaced it.*

The plan of record for [m6-the-ladder.md](m6-the-ladder.md) (the spec: goal, DoD, research). Section numbers are
stable: append, never renumber, so briefs can cite "§4.1". The process (§6) is M5's (m5-plan.md §6: M3's P1-P8 with
M4's amendments and M5 D18's model mix): one fresh lead session per item at high effort, slices under 300K of context
in their own worktrees, merges and doc passes on the cheapest model, one review per item, the live gate by the lead
alone, frames judged solo, a commit per slice through `tools/commit.ps1`. The rules are CLAUDE.md, "Hard rules" and
"Rules for agent sessions"; a brief cites them and restates nothing. M5's decisions are cited as "M5 D<n>"; this plan's
own are D1-D31 (§7), and the owner's later decisions from D32.

## 0. Status

*The status as it stood until 2026-11-22 (its last update was 2026-11-13). The plan's section 0 replaced it.*

Planned 2026-11-01 on master c6b4221a (M5 complete; the hero video merged), on the branch `m6/plan`. The owner's
decisions before planning are D1-D13 (from draft v2 and the strategist's memo, `cache/m6/m6-strategy.md` §6); the
questions asked at planning are D14-D16, answered the same day (the local model stays outside the agents' reach for
now, the two-week standing climb is on, item 0 starts at once); D32 (the same day, 14:00 UTC) runs only LM2 and LM1 on the local model and gives LM4's §9 sweep
and LM3's long-run measures to Claude (§9.1, §8); D46 (2026-11-03) makes the owner's later local-model jobs (LM5 and its
rerun, LM1 v2, LM2 v3's fact table, LM9 v2) drafts for items 3, 4, 5, 7, 8 and 9 (§2.2); the planner's defaults D17-D31 may be overruled at any
checkpoint. Budget (D22): 52.5% build plus 1.5% contingency over two meter weeks, about 2% of planning in the
week before; the meter read 82% of the week at planning, resetting 2026-11-02 09:59 UTC. **Item 0 is done** (2026-11-01:
the ladder as data, the quest loader, Winnie created and through the Academy and the Pathwarden, the outdoor fight, a fresh
climb from 1 to 10 in 92 minutes, cheat-free; §8). **Item 2 is done** (2026-11-02: the gear score, the floor of two
casters and a robe, the equip pass, the sale, the returns and the notes, the caster's mana rule; the climber bought her
Wand by play and read `casters=2`; §8). **Item 1 is done** (2026-11-03: the spell plan by the 95% rule, the credits
from level 1 and the spend, the scrivener catalog and the learn trip, the buy-trip, the VII loot rule and the picker by
band; the climber bought and learned Flame Bolt II at Holtburg by play on a fresh climb, `granted=0`; §8). Checkpoint 1
("It learns and it dresses") is reported. **Item 3 is done** (2026-11-04: the profile's new fields, the spine's seven tusker profiles and the three alternates, the
Holding's 30-minute read on BSD Mage at 300 kills an hour on half its slots; section 8). **Item 4 is done** (2026-11-04: the travel file, the portal hop and the rung-change station, the walk fixes, the learn and buy-trips by the Town Network; the hops proven live, the island leg live owed to item 7's gate A; section 8). **Item 5 is done** (2026-11-04: the quest profile whole, the step vocabulary and the headless Yes/No, the timers per character, the quest station and the shared step runner, the kill-task and trophy shapes, the nine tusk files, the autopilot's tusk errand, the Cave of Alabree; the builds proven live, the quests' live proofs owed to item 7, `m6-quest-loopbacks-wield`; section 8). Checkpoint 2 ("It travels and it quests") is answered (D63). **Item 6 is done** (2026-11-04: death on the ladder (the vitae ledger, the drop rule and `none-needed`, the corpse run by the travel file and `route=leg`, the retreat rule, the climb resumed) and the automation menu (the "Jobs" button, the job list, `/auto <task>`, the hand-back), the bind's `tied=skipped`, the castable bolt; the gate passed live, the island corpse run proven live, the outskirts loopback owed to item 7; section 8). **Item 7 is done** (2026-11-07: gate A: a fresh `Winnie` reached level 20 with `granted=0`, by the ladder's rung changes, and turned in the Female Tusk live; "one night" and "unattended" were not met: 33 hours and 21 restarts, the item's fixes between them; section 8). **Item 7's finish** (2026-11-08: retail's coin on a corpse by the server mod, D111; the owner's cap on Max Health and each attribute, D112; item 7's open rows, section 9's last block; the fresh 1-20 sprint is its own record: level 19 of 20 in one unattended night, 0 restarts, 1 death, the Female Tusk turned in; gate A's bar is still not met, section 8). **Items 8 and 14 and the player rules are merged to master unfinished** (2026-11-13, D134: item 8's six quests and the survival layer, item 14's buff bot and its build, the Abode from 40, D128-D133; section 8). **Next: the climb built out as Qwinnie climbs (D131), the stamina line (D133) and Alchemy by play (D132); the wand when she can wield it; then items 9, 11, 12.**

(Each lead appends its item's line to §8: what changed from the table, the agent size table, the gate numbers, the live
rounds, the mod installs, the spend by the meter.)

## 1. The read map (master c6b4221a; read by section or line range, never a whole file)

*The read map of 2026-11-01, pinned to M5's last master. The plan's section 1 replaced it.*

| Area | Where | What a lead reads first |
|---|---|---|
| The spec and this plan | `docs/milestones/m6-the-ladder.md` (§2 DoD, §5 research), this file (§2-§5, §7, §9) | the item's DoD rows, research subsections, decisions and §9 rows |
| The strategy and the notes | `cache/m6/m6-strategy.md` (§1 the road, §2 the seat, §3.2 the proofs, §7 the seed list), `level-ladder-note.md` (§3 the fresh mage, §7 elements, §11 gearing, §12 quests, §13 the path), `dungeon-shortlist.md`, `atlan-wand-plan.md`, `cache/m5/xp-optimization.md` (all gitignored) | by the item's headings |
| M5's record | `docs/milestones/m5-plan.md` §7 (D1-D159), §8 (item 7's long run, item 8), §9; `m5-first-dungeon.md` §5.2-§5.7, §7 | the decisions an item cites |
| The session layer | `docs/session.md` §8 (character creation), §25 (the Academy exit), §29 (the mage and its build), §41-§42 (journeys, fresh characters), §52-§54 (the profile, logistics and death, the outer loop and the dial), §56 (the fight's toolbox) | by the item |
| The profiles | `src/Lifestone.Client/Session/Grounds/` (`HuntingGround.cs`, `GroundCatalog.cs`, `GroundDraft.cs`, `GroundTour.cs`, `RespawnSchedule.cs`, `WorldSqlDump.cs`, `profiles/*.json`: the den, the belt, the forest, the Temple 40+) | items 0, 3, 5 (the quest profile is its sibling) |
| The mage | `Session/Mage/` (`MageTemplate.cs`, `MageSpendingPlanner.cs`, `XpSpendRule.cs`, `LevelFloor.cs`, `ComponentFloor.cs`, `FightPicker.cs`, `WarSpellPicker.cs`, `TargetHealthModel.cs`, `SelfEquip.cs`, `KeepAsideRule.cs`, `MageLootRules.cs`, `GearKit.cs`, `ItemManaKeeper.cs`, `DeathHandler.cs`, `LogisticsCounters.cs`) | items 0-2, 6 |
| The journeys and stations | `Session/Scenarios/Journey/` (`JourneyPlans.cs`, `JourneyStations.cs`, `TravelStations.cs`, `ResupplyStation.cs`, `BuildStations.cs`), `Scenarios/FreshPurge.cs`, `FreshRefill.cs`, `AcademyExitScenario` | items 0, 1, 4 |
| The autopilot and the dial | `Session/Autopilot/` (`AutopilotScenario.cs`, `.FullAudit.cs`, `RecoveryTable.cs`, `AutopilotWatchdogs.cs`, `AutopilotCheckpoint.cs`), `RetailUi/Chat/ChatCommands.cs`, `Session/Contracts/HumanKeyLock.cs`, `RetailUi/Lifestone/ToolsPanel.cs` | items 0, 6 |
| The wayfinder | `docs/wayfinding.md`, `src/Lifestone.Client/Movement/Wayfinding/` (`NavRunner`, `PathPlanner`, `RoomGraph`) | item 4 (the island, the water) |
| The checks | `tools/smoke.ps1`, `slice-check.ps1`, `live-gate.ps1`, `soak.ps1`, `soak-watch.ps1`, `soak-report.ps1`, `tools/lib/**`, `tests/Shared/test-count-baseline.json` | every item's check slice |
| The world data and the corpus | read-only SELECTs through `server\runtime\mariadb-ace.cnf` (the lead's backend only); the pinned world SQL parsed read-only by `WorldSqlDump`; the corpus at `<repo>\..\ACOracle` (M5 D11: `world/npcs`, `world/creatures`, `data/quests.jsonl`, the wiki walkthroughs) | items 0, 3, 5, 7, 8 |
| The local model's drafts | `cache/local-model/prompts/` (the job prompts and `_rules.txt`), `cache/local-model/<job>/` (each job's output, `DONE.md` when finished; the queue's `CHECKED.md` is its own script check, not §2.2's); the jobs of D32 and D46 (§2.2) | item 3 (LM2 v3 and its fact table, LM5 and LM5 v2), item 4 (LM5's routes), items 5, 7, 8 (LM1 v2, LM5's tusks), item 9 (LM9 v2's census) |
| The long run | `<repo>/.claude/worktrees/m5-7/cache/soak/20261030T143752Z/` (the log parts, `report.txt`, `watch.csv`); keep the m5-7 worktree until item 11's soak has its own figures; the measures of it (D32) are `cache/m6/longrun-measures/` | item 0 (the check of the measures), the optimizer |

### 2.2 The local model lane (D14, D20)

*One bullet of the section: the first jobs (D32) and the list of LM1 to LM8 as first planned. The rest of the section is in the plan.*

- **The jobs (amended by D32).** The model runs **only LM2, then LM1**; LM3 and LM4 will not run, and LM5-LM8 are not
  written unless the owner hands the model more. LM4's sweep was done by the planner (§9.1); LM3's measures were pulled
  by a Claude agent with a read-only script (`cache/m6/longrun-measures/`, §8). The planned jobs fall to Claude: LM5's
  ground facts to item 3's research (Haiku lookups, each fact cited), LM6's tusk quests to item 5's, LM7's digest to
  the clerk's script (§2.1), LM8's doc sweep to item 12's doc pass. The original list, for the record: Handed over 2026-11-01 (none had written an output folder when this plan was written): **LM1** quest
  fact sheets (items 5, 7, 8), **LM2** ground fact sheets for the seed list's twelve grounds (item 3), **LM3** the long
  run's measurements (item 0: closes `m5-batch-figures`, `m5-leave-refresh-bound`, `m5-run-payback-live` and gives the
  rates file its den row), **LM4** the first-pass triage of §9's rows (item 0's sweep). Use what is done, check it, and
  never start a job that duplicates one still running. Planned, written by item 0's lead from the same template and
  handed to the owner to run by hand (D14): **LM5** ground facts for the grounds the strategist added (the Holding first, the Temple 20-40, the
  Cavern, the Emporium, Plated Rifts, Rampage Bluff, Vengeance Caverns, the Chapel of Mowen); **LM6** the island's tusk
  quests and Oolutanga's NPCs; **LM7** the standing digest of a gate or a soak log (counts, timelines, `Z ERROR `
  lines, anomalies) for the optimizer's clerk; **LM8** the doc consistency sweep at item 12 (stale names across docs:
  the old rungs, VII from Eastwatch, Num Lock).

## 3. The waves

*Two paragraphs of the section: the budget of 2026-11-01 over two meter weeks, and the cut line for 80-126 as written at planning. M6 now ends at level 80 (the owner, 2026-11-16); the plan's section 3 says so.*

**Two meter weeks (D2):** week 1 is items 0-7 (32%), ending at checkpoint 3; week 2 is items 8-12 (20.5%). Each week
stays under the 45% stop line; the contingency pays the optimizer's issues 2-3. A lead asks before exceeding its item's
share by 20% (M3 D5), and each checkpoint re-estimates the waves left.

**The cut line for 80-126 (D3, the owner's named first cut):** item 11 whole (4%) and the Holding's profile and read in
item 3 and the VII rule in item 1 (about 1%): **about 5% saved; M6 ends at "80 reached, the den as home", M7 opens with
the Holding.** The buy-trip stays (D12); the round stays (gate E runs on a built character).

### 3.1 Item 14 The buff bot (added 2026-11-11; branch `m6/14`, cut from `m6/8` on 2026-11-11 at the owner's word to build it now: item 8's merge waits for the long round, and item 14 merges after it)

*The record of item 14: what it is, its numbers, its slices, what slice S0 found, the second profile `all`, the den run. The plan's section 3.1 keeps a short statement of the item and what it still owes. On the mod's install, the plan's section 5 is the rule.*

**What it is.** In retail a buff bot was another player's character run by a script: a tell with a word, and it cast a
set of buffs on the teller. Lifestone has one player, so the bot is built in (D124): a mage the server mod places in
Holtburg, who hears a tell and casts through ACE's own spell code, with the cast's motion, words and effect. It is an
option of the autopilot, on by default, and the player can turn it off (D125). It is a Sho in Koujia armour (D126).

**The rule it keeps (D127).** The bot casts only what one player can cast on another: the Other spells of Creature
Enchantment and Life Magic at level VII (each attribute, each mastery, Armor, the protections, the three regenerations),
each for the spell's own hour. An Impenetrability or a bane cast at another player lands on that player's shield and on
nothing else (ACE `WorldObjects/WorldObject_Magic.cs` 2096-2140 @95ef426d: the self branch takes every worn piece, the
other branch the first enchantable shield, else "fails to affect"), so the climber's robe stays her own to bane. That
is what makes the build of this item: Item Enchantment first (her banes and Lifestone Recall), Mana Conversion next,
Creature Enchantment last (the bot covers what it bought).

**What the numbers say (read 2026-11-11 from the spell tables; slice S0 checks each).** A level VII attribute or
mastery line is +40, so War Magic gains about 60 (the mastery, and a quarter of Focus and Self): one bolt level sooner
all the way (III at about level 6, IV at about 15). Armor VII is +225 and Bludgeoning Protection VII leaves 0.35 of a
blow. The climber's own buff pass, which passes her regeneration from the Burrow's gate to level 32 and drank fifty
Mana Potions at one start of the long round, shrinks to her item lines. A level VII line lasts one hour.

**Slices** (each ends with `slice-check`; the mod slices are the lead's to install, `-ModOnly`, at a natural stop of
any live game):

| Slice | Content | Check |
|---|---|---|
| S0 | **Facts, read-only.** The level VII Other spell of every profile line, by id, with its duration and what it stacks over (a higher line of a category replaces her lower one); ACE's path for a creature casting a helpful spell at a player (the resist step, the registry, the duration); the mod's way to place a world object and to hear a tell with no database write; the Koujia pieces and a Sho body by SELECT on the offline world copy; a standing spot by Holtburg's lifestone that no walk route of the travel file crosses (a dat check); `SkillCreditPlan.Schedule` for the order Item Enchantment, Mana Conversion, Creature Enchantment; the spell plan's bolt level by level with the bot's lines up | a fact table under `cache/m6/14/`, every row with its source |
| S1 | **The bot in the mod.** `BuffBot`: placed when the mod is ready and removed at the stop, no database write; the profiles as data (`tusker` and `tuskers` first: every attribute, every mastery she can use, Armor, Bludgeoning Protection, Regeneration, Rejuvenation, Mana Renewal; `help` lists the words); a tell from a player within reach starts the profile, one cast after another at a real caster's pace; a tell from too far, an unknown word, or a second teller is answered by a tell that says why; a word for banes answers that only a shield takes them | `BuffBotTests` in the server mod's tests: the profile parse, the reach rule, the order, each refusal's reply; loopback: one tell, every line of the profile on the teller |
| S2 | **The stop at the bot.** The option (`OptionCatalog`: on by default; the dial's job list shows it and switches it); a journey station: check before (the bot stands at home; what her lines have left), walk to within reach, the tell, each enchantment read as it lands, check after (every line of the profile up with most of its hour), one named recovery (the tell once more), then her own pass, loud; the refresh rule (a way home with a bot line under ten minutes stops at the bot; in the field a line about to lapse is a trip home like a supply line); her own pass skips a line the bot's stands over | `BuffBotStationTests`; the `[ladder]` line reads `buffbot=on` or `off` |
| S3 | **The build that leans on it.** The credit order by the option, as data (a fresh climber only: a character keeps what she trained); the experience shares (Mana Conversion's ranks); the rung gates' second form (the bot's lines up, her own Impenetrability and bane at the level she reaches, and a castable Lifestone Recall: `m6-gate-recall-castable`); the first scrolls (no Armor Self and no protection scroll is bought; the item lines come first) | `SkillCreditTests`, `RungGateTests`, `SpellPlanTests` for both forms; with the option off every test of today passes unchanged |
| S4 | **The look.** A Sho mage in Koujia armour with a name, an idle stance, and the cast's motions seen from the player's camera; frames at 800x600 for the owner; anything that stands in for final art is said to be a placeholder | frames judged by the owner |
| S5 | **The gate.** A fresh climber from 1 to 20 with the bot on, beside the long round of 2026-11-11 (level by the hour, deaths, kills an hour, the share of time at rest, potions drunk); the same build with the bot off | the `[ladder]` lines of both; the record in section 8 |

**Rules this item touches.** The bot is a creature the mod places, not an account and not a character, so CLAUDE.md's
accounts rule is unchanged; the mod's install is `setup-server.ps1 -ModOnly` (pre-authorised) and a backend restart,
which a live game does not survive, so it waits for a natural stop. The climber is still granted nothing (D10, D34):
a buff is cast on her, nothing is given to her.

**What slice S0 found (2026-11-11; the fact table is `cache/m6/14/s0-facts.md`) and S1 built on.**

- **The bot hears a direct talk, not a tell by name.** ACE sends a tell by name to online players only; a talk to an
  object's id runs that creature's own answer (ACE `Network/GameAction/Actions/GameActionTalkDirect.cs` 21-50 @95ef426d).
  So the client talks to the bot by its id (slice S2 adds the action), and the bot's id is fixed: a static id of
  Holtburg's landblock that the world database does not use. ACE saves no static object that did not come from the
  database, so the bot is in no save.
- **No patch, so its answers are data.** The mod patches nothing in ACE and ACE calls no mod code on a talk. The bot is
  one of ACE's own creatures made from a weenie held in memory, and each answer is an emote set on that weenie (a
  direct talk whose text is the word): turn, tell, the casts, tell. ACE's emote manager paces the casts by their
  wind-up and drops a second talk while an answer runs. D138 changes this: each answer is now a hook (a stamp on the
  bot's own quest registry, then ACE's `Activate` emote on the bot itself, the mod's own subclass of ACE's creature), so
  the mod's code answers, charges, casts by a player's rules and walks to the shop; still no patch.
- **Two differences from a player's cast, both named TODOs (both closed by D138):** ACE's emote cast says no spell words
  (`m6-buffbot-spell-words`) and checks no range, so the reach is ACE's own for a direct talk, the teller's landblock
  and the ones beside it (`m6-buffbot-reach`); the autopilot walks to five metres first. The refusals S1's row names for
  a tell from too far and for a second teller are therefore ACE's (no answer), not the bot's own lines.
- **The spells** are the Other spell of each line at level VII, one id under the Self spell of the same line and in its
  category (`BuffBotSpellsDatTests`, on the dats). ACE stacks by category and power, so the bot's line stands over hers
  and a cast of her own under it is spent for nothing: the client must read a line as up by category and power
  (slice S2), or her pass recasts under the bot's and the gates read the lines as down.
- **His name** in `BuffBotWire.Name` is a placeholder until the owner names him.

**The second profile, `all` (the owner, 2026-11-12).** The tuskers' profile holds one protection, Bludgeoning, and a
creature with piercing and lightning attacks killed her in 50 seconds under it. For a run through the Direlands at
level 40, where every damage type is met, the bot knows a second word, `all`, and she says it by default.

- **Its lines (28).** Every line of the tuskers' profile, first and in its order, so whatever reads a line of the
  tuskers' (the rung gates, the Strength floor, the start's read) finds it in both. Then the six other elemental
  protections (Blade 2150, Piercing 2160, Fire 2156, Cold 2154, Acid 2148, Lightning 2158), Magic Resistance 2280,
  Impregnability 2242 and Arcane Enlightenment 2194. The ids are the world copy's spell table's, read 2026-11-12,
  and `BuffBotSpellsDatTests` proves each from the dats.
- **The mechanism is the tuskers', unchanged.** The bot casts the Other spell of the line at level VII, one id under
  the line's Self spell and in its category, for the spell's own hour. The client reads a line of the bot's by that
  spell's id in her enchantments (`BuffBotRule.Read`), and her own pass reads a line as up by category and power, so
  it never recasts under the bot's. She holds no line of the six protections, so each goes by the dat's name of its
  Self line ("Piercing Protection Self"); the three skill lines are lines of her own profile.
- **Left out, by name.** Mana Conversion Mastery is not left out: it is the tuskers' Mana Mastery line. Deception
  Mastery: no rule of hers reads Deception. Healing, Leadership, Fealty, the assessment, weapon and trade skills: not
  a mage's. Impenetrability and the banes: D127, her armour lines stay her own. Arcane Enlightenment is in because
  one rule of hers reads Arcane Lore (an item's spells need it to light).
- **The word is an option.** `--autopilot-buff-bot-word`, default `all`; `tusker` is still accepted and asks for the
  profile of before. Every rule reads the profile the word asks for: the stop is due when a line of it is down or has
  under 45 minutes left and is done only when every line of it is up; the trip home (7 minutes) and its urgent form
  (4 minutes) key on the least seconds any of its lines has left; the bot's cover is its lines. The catalog sells none
  of the nine new lines and no gate names one, so what she learns and buys is the same under both words.
- **How long the stop takes.** ACE paces an emote cast by the wind-up and the follow-through. Live (2026-11-12 00:49
  UTC) the tuskers' 19 lines took 28 s from the word: 2 s to the first, 1.5 s a cast. At that pace the 28 lines of
  `all` are about 42 s, 13 s more; this is computed, not yet seen live. The station allows 8 s a line and 30 s more
  (254 s for 28 lines), which still leaves the first line fresh when the last lands.
- **A mod that does not know the word.** A server mod installed before this change answers `all` with its help line
  and casts nothing. The stop then fails at once by name (`word-unknown`), her own pass runs, and no second tell
  waits out the answer's time. The mod must be installed again for `all` to be cast.

**The den run (2026-11-12, `m6-den-run`; branch `m6/14-denrun`).** The owner's decision: at level 40 she makes one
run to a Black Spawn Den's entrance, light and fully buffed, never stopping to fight; goes in, waits a minute, comes
out by the den's own exit, ties her portal recall at the entrance and goes home. After it the den is reached by
Primary Portal Recall.

- **The order.** `--autopilot-den-run` (off by default; the task `den-run` of the level up job; `tools/climb.ps1
  -DenRun`). In order: one forced trip home with its sale (the learn plan reads Primary Portal Tie and Primary Portal
  Recall first while the order stands; the trip ends at home), the stop at the buff bot when a line is due, her own
  pass, the check, the run, the stop. It stops `den-run:tied`, or by the failure's name under `den-run:`. The level
  stop rule is not read while the order stands.
- **The refusals, each by name, before the run:** `den-run:refused:level:<n><40`, `bot-off`, `bot-word:<word>` (the
  word must be `all`), `bot-lines:<up>of<n>` (a line down or under 45 minutes), `no-spell:<spell>` (Primary Portal
  Tie, Primary Portal Recall, Lifestone Recall), `burden:<percent>` (100% of the capacity or over: ACE's
  `EncumbranceSystem.GetBurdenMod` slows a body from 1.0), `not-home`.
- **The den.** The only portal chain open to a level-40 character that ends within 2.5 km of an entrance leads to the
  entrance at 60.0S 57.6W (portal 7246, landblock 0x3734), whose den is landblock 0x0103. It is the Aluvian den's
  copy: the same 653 cells on the dats and the same world rows but for the heritage chest (3994 for 3985) and the
  Surface Portals (7247 for 7243) (`DenCopyDatTests`, `DenCopySqlTests`). Its profile is `black-spawn-den-sho.json`:
  the Aluvian profile with the landblock read as 0x0103, its own tie record and entry (7246) and its exit (7247,
  which drops 27 m from the entrance). The name Sho is the file's, from the chest's weenie. The den's first exit
  stands behind no-go cells, so a leg to the exit takes back the two between it and the arrival's hall
  (`GroundRooms.ExitWay`: 0x0343 and 0x035C; 19.6 m from the arrival, walked on the dats); the fight's walks do not.
- **The route** (`travel-routes.json`, route `den-run` of `black-spawn-den-sho`, taken only by name): the Town
  Network; Danby's Outpost (portal 43003); 253 m on foot to the Desert March Portal (9685), across about 96 m of
  shallow water; inside its dungeon (0x02AA) 828 m over 102 rooms, down five storeys, to the Black Hill portal (2328),
  with 21 of the dungeon's 61 creature rows standing in rooms of the way (levels 30 to 80); then the run.
- **The run is not straight.** The straight 1,395 m crosses ground too steep to stand on from 694 m and the body's
  physics refuses it 692 m along. By one bend, at (40.5, 120.5) in 0x3932, both halves are straight lines the physics
  confirms: 956.8 m, a turn of 30.7 degrees, 486.8 m; 1,443.6 m in all. Encounter rows of the Obsidian Outer Mix
  Generator within 25, 40 and 60 m: 6, 12 and 22 (the unwalkable straight line: 5, 10, 14).
- **Run only** (`JourneyFacts.RunOnly`, `TravelLegRunOnly.cs`). No walk stops for an attacker, none fights back and
  none retreats; the survival layer and the vitals guard hold nothing. The one thing done for her health is a health
  drink on the move (ACE refuses a drink only to a body that is busy, teleporting or in the air: Food.cs:47-57). She
  casts nothing on the road: a cast needs her standing, and a recall teleports 2 s after its cast lands
  (WorldObject_Magic.cs:1136-1141). The overland legs are walked straight, in pieces of 96 m that the physics checks
  before each step; a piece it refuses hands the rest of the leg to the planner, by name.
- **One attempt an order.** A death while the run's station runs ends the run (`den-run:died:<stage>`): one line
  says where and by what, no death station is entered, the corpse is not fetched. A run that was cut is not begun
  again (`den-run:cut`). A relaunch with the switch is a new order.
- **Not seen live.** Everything above is from the dats, the world copy and ACE's source. Open, by name:
  `m6-den-run-live` (the first live run), `m6-den-run-drink-feet` (whether the body keeps its feet under the server's
  Drink motion), `m6-den-run-ladder` (the ladder file names no den rung for `black-spawn-den-sho` yet).

**Left as TODOs (section 9):** `m6-buffbot-real-character`, `m6-buffbot-price`, `m6-buffbot-profiles` (still open:
a profile by ground and by element),
`m6-buffbot-towns`, `m6-buffbot-spell-words`, `m6-buffbot-reach`.

## 4. Wave 0's slice table

*Wave 0's slice tables: items 0, 1 and 2, all done.*

Every slice: a fresh agent (the model by D23), 60-120 calls, under 300K of context, in its own worktree cut from the
item branch `m6/<item>` (`.claude/worktrees/m6-<item>-<slice>`, `git config core.longpaths true`); at most four files
to create and eight to edit; one acceptance command (`slice-check.ps1 -MinTests <count> -Steps <steps> -Rerun`, with
`-Exhaustive` for a slice that touches `src/Lifestone.Data` or the Client folders M4 D30 names); one Godot step at most;
the handoff file `docs/handoff-m6-<item>.md` in the branch (removed before the merge). A new judge or verdict field is
report-only in the slice that adds it. The test baseline is the count `slice-check.ps1` reports on master at the item's
start (M5's end: 11,674 default and 775 Exhaustive; M4 D28: a floor only the lead lowers, for deletions it names).

### 4.1 Item 0 The ladder's facts, the ladder as data and the fresh character (branch `m6/0`, cut from `m6/plan`)

**W0 (the lead; read-only plus the SELECTs; the backend started and stopped by the lead):**
- the SELECTs of the spec's §5.7 (D28), each answer written into §8 and the spec's §5 amended where it disagrees: every
  spine and Holding generator's slots and delay (`landblock_instance`, the links); the Rampager's, Slave's, Redeemer's,
  Minion's health, Magic Defense and attributes; each dungeon portal's MinLevel; the Platinum and Pyreal Scarab sellers
  (Fort Tethana's archmage against the relay's seven); the scriveners' VI and VII stock (Stonehold, Eastwatch, Fort
  Tethana); Brighteyes' tusk awards and each tusk's drop source; the Academy's and the Pathwarden chest's quest flags;
- the local model's outputs (D32: LM2, then LM1, are the only jobs): for each with `DONE.md`, the §2.2 check and
  `VERIFIED.md`; a job still running is left alone. The long run's measures (`cache/m6/longrun-measures/SUMMARY.md`, a
  Claude agent's, D32, five figures checked by the planner): record `m5-run-payback-live` closed and copy the den row
  into `cache/m6/rates.md` (§8, §9);
- the §9 sweep is done (§9.1, D32): land its tag edits (the list in §9.1, comments and guard texts only, a test's
  asserted string changed with it) and record each closed row; the old wording, for the record: every "close candidate" of §9 checked in the code and closed with its
  evidence, its stale tag removed; every other row confirmed in its item;
- the M5 templates copied to `cache/m6-prompt-templates.md` with the names changed, the rules block compared with
  CLAUDE.md's.

| Slice | Scope | Files (create / edit) | Acceptance | Size |
|---|---|---|---|---|
| a1 the ladder | `Ladder` and `LadderLoader` over `ladder/war-mage.json` (the rungs of the spec §5.2 with the move-on rule's fields, the spell level by the fizzle rule as a plan value, the element, the route's key); every rung's ground resolved through `GroundCatalog` or named as "profile due in item 3" (a loud load error unless the rung is marked pending); `LadderTests` (load, order, bands contiguous 1-126, every pending rung named) | create `Session/Grounds/Ladder.cs`, `LadderLoader.cs`, `ladder/war-mage.json`, `LadderTests.cs`; edit `GroundCatalog.cs`, the csproj's embedded resources | `slice-check -MinTests <base>` | Opus high, ~90 calls |
| a2 the quest loader | `Quest`, `QuestStep` (the vocabulary as an enum; only `go`, `talk`, `use`, `give`, `pick-up` implemented, the rest loud "not yet"), `QuestCatalog`, `QuestTimers` (per character, from the server's quest stamps), the Academy and the Pathwarden chest as the first two quest files | create `Session/Quests/Quest.cs`, `QuestCatalog.cs`, `QuestTimers.cs`, `quests/academy.json` and `pathwarden.json`, `QuestProfileTests.cs`; edit the csproj | the same | Opus high, ~100 |
| a3 the fresh character | the creation template without Alchemy (D34; D6 amended) and no Melee Defense (D5) in `MageTemplate`; the autopilot's `--fresh-character` for `Winnie` (D7; the D44/D45 purge pattern); the Academy and the chest as stations reading a2's quest files (the Calling Stone, the leather, the token, the robe, gauntlets and trinket worn, the sollerets kept (F1)); `granted=0`. (D33: a3 is split into a3a, the climber and the Pathwarden, and a3b, the Academy by play; a5, a6, belt and the fixes F1-F4 were added by D33.) | edit `MageTemplate.cs`, `BuildStations.cs`, `JourneyPlans.cs`, `AcademyExitScenario.cs`, `FreshPurge.cs`; create `FreshClimberTests.cs`, the loopback class `AcademyChestLiveTests.cs` (the lead runs it) | `slice-check -MinTests <base> -Steps login-check` | Sonnet, ~100 |
| a4 the first rung and the job | the `level up` job's first form in the autopilot (the ladder's rung for the level, the outskirts profile, the move-on rule read; the `[ladder]` line, report-only, D27) | edit `AutopilotScenario.cs`, `AutopilotOptions.cs`, `OptionCatalog.Headless.cs`; create `LadderLineTests.cs` | the same | Sonnet, ~80 |
| t the Timing tier | the flakes of §9 ("the tests") moved to the Timing tier (M4 D8) with a named reason each, or fixed if the cause is found in an hour; `forced-no-unjudged` | edit the named test files, `tools/slice-check.ps1`, `tests/Shared/**` | `slice-check -Gate` | Sonnet, ~70 |
| ~~lm the local model's next jobs~~ | dropped by D32: LM5-LM8 are not written; their work falls to Claude (§2.2) | none | none | none |
| D, R, F | the doc pass (docs/session.md: the ladder, the quest loader, the fresh climber; the spec §5 amended by W0), the review, the fix slice | docs | `slice-check -Gate`; the live gate green; the climber's evening run | Haiku, Opus, Sonnet |

**The item's live proof:** a fresh `Winnie` from level 1 to 10 unattended in one evening (the display held on), judged
on the `[ladder]` line (report-only, D27) and the loopback `AcademyChestLiveTests`; the M5 live gate's lanes green.

### 4.2 Item 1 Spells by level, the buy-trip and the VII rule (branch `m6/1`, cut from master 00184d7c)

Sliced by item 1's lead from a read-only map (`cache/m6/1/map.md`, 2026-11-02; the world rows in `cache/m6/1/sel-*.tsv`,
read offline from the pinned world SQL that `WorldSqlDump.cs` names, D28). The map's facts the slices rest on: **the
scroll shops are not the spec's** (Holtburg's scriveners sell every school I-IV on foot; Fort Tethana sells only VI, at its
Grand Master Scriveners; Sanamar sells I-IV; level V is sold only at Plateau Village, Qalaba'r and Dryreach, all on the Town
Network, and Westwatch; the spec §5.5 and the strategy §1.4 are corrected by the doc pass); ACE's 95% line is 43 over the
spell's power, not 42 (`SkillCheck.GetMagicSkillChance`, `WorldObjects/SkillCheck.cs:19-22` @95ef426d: +42 is 0.9498);
the client already has the formula (`GearCasts.Chance`, `Scenarios/GearScenario.cs:1253`); the climber spends experience
only on a logistics trip and trains nothing from the levels' credits (61,527 XP and 13 credits unspent at level 10 in item
0's climb; `IActionApi.TrainSkill` exists, only the build scenarios call it); a scroll's spell id is on the wire without an
appraisal (`WeenieDesc.SpellId`) and ACE always lets a character read a VII scroll (`CanReadScroll`,
`WorldObjects/Player_Skills.cs:458-471`); no station walks a Town Network hop yet (item 4's), so the climber's V, VI and
buy-trip towns are loud stops until it lands (D40). `Winnie`'s next level by the rule is II (War Magic 106 buffed at level 10:
II at 0.980), sold in Holtburg on foot (20216, the Flame Bolt II scroll 5998), so the item's live proof needs no hop (D42).

| Slice | Scope | Files (create / edit) | Acceptance | Size |
|---|---|---|---|---|
| a the spell plan | `SpellPlan` (pure): ACE's chance from a skill against a spell's power, the plan's chance a ladder source value (0.95, D4); a level's projected base War Magic (the climber template plus `MageSpendingPlanner.Compute` at the level's total XP, `MageBuild.Traditional`); the per-rung `spell_level` of `war-mage.json` written from it and pinned by a test against the computation (D26); at run time the ladder job's cap and cast chance by D41; the bolt line per element (`m6-ladder-element-line`) | create `Mage/SpellPlan.cs`, `SpellPlanTests.cs`; edit `ladder/war-mage.json`, `Ladder.cs`, `LadderLoader.cs`, `AutopilotScenario.Ladder.cs`, `LadderTests.cs`, `LadderLineTests.cs` (and the fight's chance pass-through) | `slice-check -MinTests <wt>+new` | Opus high, ~60 |
| f the picker by band | the debuffs below VI (`FightDebuffs` rows I-V from the spell table, the level by the plan; the VI/VII-only rule of `FightScenario.Picker.cs:231` gone), the bolt's numbers when the war picks are empty (`f10-picker-data`, logged 130 times in item 0's climb), `m5-war-pick-data`, `f11-unknown-kind`, `f10-debuff-gesture`, `opener-unknown-line`; the band-only rows re-placed by name | edit `Mage/FightDebuffs.cs`, `FightPicker.cs`, `WarSpellPicker.cs`, `Scenarios/FightScenario.Picker.cs`, `FightScenario.WarPick.cs`, `FightScenario.Opener.cs`, their tests | the same | Opus high, ~60 |
| g the constants and the formula | the long run's measures (`BatchLineSeconds` 2.0, `LeaveRefreshBoundSeconds` 45, `TripSeedSeconds` 85: `m5-batch-figures`, `m5-leave-refresh-bound`), the recovery pass's stagger (`m6-buff-recovery-batch`); `AccountFormula` (pure: the foci formula when the school's foci is held, else the account's full formula) read by `LevelFloor` and `ComponentFloor` (`m6-account-formula-plan`, `m6-outskirts-account-formula`) | create `Mage/AccountFormula.cs`, `AccountFormulaTests.cs`; edit `FightScenario.Refresh.cs`, `AutopilotScenario.cs` (one line), `LevelFloor.cs`, `ComponentFloor.cs`, the floor and refresh tests | the same | Sonnet, ~45 |
| b the credits and the spend | `SkillCreditPlan` (pure: the dat's credits a level, the template's unpaid order, the cost) and the train step (check, `TrainSkill`, check; a refusal named, never retried); train, then spend, at each level-up in the level up job and before a pending rung's stop; the Strength weight in the climber's shares (the ranks that carry the rung's burden under 100%, each rank 150 burden units, ACE `GetEncumbranceCapacity`, `Player_Inventory.cs:46-51`; `m6-climber-strength`); `trained=` and `spent_xp=` on the `[ladder]` line | create `Mage/SkillCreditPlan.cs`, `SkillCreditTests.cs`; edit `XpSpendRule.cs`, `MageSpendingPlanner.cs`, `MageTemplate.cs`, `Journey/LogisticsStation.cs`, `AutopilotScenario.Ladder.cs`, `XpSpendRuleTests.cs` | the same | Opus high, ~65 |
| c the scriveners and the learn trip | the scrivener catalog (data from `sel-scriveners.tsv` and `sel-scroll-rows.tsv`, every row cited); its home-town vendors merged into the ground's vendor view at load; `PlanLearns` from the plan (D41's learn target) beside the ground's list; the trip trigger `learn:<spell>`; an off-home town a loud stop `TODO(m6-scrivener-town-network)` (D40); `scrolls_bought=` filled; the loopback class (the Throwaway built to the VI band, D39: VI bought at a Grand Master Scrivener and read), written and compiled | create `Grounds/scriveners.json`, `ScrivenerCatalog.cs`, `ScrivenerCatalogTests.cs`, `Loopback.Tests/Session/ScrivenerLearnLiveTests.cs`; edit `ResupplyStation.Learn.cs`, `GroundCatalog.cs`, `LogisticsCounters.cs`, the learn tests, the mage build's character name (a parameter, D39) | `slice-check -MinTests <wt>+new -Steps login-check` | Opus high, ~80 |
| d the buy-trip | `BuyTripStation` (D12): due from the plan's first carried scarab (VI Pyreal, VII Platinum, D4); the archmage from the catalog (Zisaha 2314, Fort Tethana); the travel by the seam (D40: the climber's hop a loud stop `TODO(m6-buy-trip-town-network)`, a built character's budgeted teleport named); the buy at the floor through `IActionApi` with check, act, check; `LogisticsStation`'s `TODO(m5-platinum-stock)` stop becomes the trip; `StationKinds.BuyTrip`; the loopback line (the Throwaway, one Pyreal Scarab) | create `Journey/BuyTripStation.cs`, `BuyTripTests.cs`, `Loopback.Tests/Session/BuyTripLiveTests.cs`; edit `JourneyPlans.cs`, `JourneyStations.cs`, `LogisticsStation.cs`, `LogisticsCounters.cs`, the logistics tests | the same | Opus high, ~70 |
| e the scroll keep rule | `ScrollKeepRule` (pure: a Writable whose spell id is a level of the plan's line above the book's highest, readable by ACE's rule; VII always) wired by item 2's thresholds hook in `FightOptions.EffectiveLootThresholds`; `ReadScrolls` reads a kept scroll on the next trip; `m6-vii-loot-rule`, `m6-scroll-read` | create `Mage/ScrollKeepRule.cs`, `ScrollKeepRuleTests.cs`; edit `FightOptions.cs`, `ResupplyStation.Learn.cs` (and the one hook in `MageLootRules.cs` only if item 2 has not landed it) | the same | Sonnet, ~40 |
| D, R, F | the doc pass (docs/session.md: the spell plan, the credits, the scriveners, the buy-trip, the keep rule; the spec §5.5 and the strategy's scroll towns corrected; §9's item-1 rows closed or re-placed), the review, the fix slice | docs | `slice-check -Gate`; the lead's loopback runs; the climber's probe | Haiku, Opus, Sonnet |

Order: a, f and g in parallel; b and c after a (b and c share no file); d after b and c; e after c and after item 2's merge
(the thresholds hook is item 2's file). `AutopilotScenario*.cs` are item 6's (items 0 and 2 touch them): item 1's hunks are
small and named in §8. **The item's live proof:** the climber learns her next spell level by play at her band (D42: Flame Bolt
II at Holtburg's scrivener, the credits trained and the experience spent at the level-ups, `granted=0`); the loopback classes
(the first VI at the band the plan names, one buy-trip line) run by the lead; the M5 live gate's lanes green.

**As built (M6 item 1):** the slices run were a, f, g, b, c, h1, h2, w, e and d, then this doc pass. Three slices were added to the table: h1, h2 and w carry the account formula to the floors' callers that the table did not name, and h2 also changed the climber's unpaid order to Creature, Item, Mana Conversion (Item at 16, D43). Slice d took c's ladder fields (`scrolls_bought=`, `learned=`) and the learn hold for a short purse, and slice e wired the keep rule in `FightScenario`, not `FightOptions.EffectiveLootThresholds`.
### 4.3 Item 2 Dressed by rule (branch `m6/2`, cut from master 00184d7c; §4.2 is left to item 1)

Sliced by item 2's lead from a read-only map (`cache/m6/2/map.md`, 2026-11-02). The map's facts the slices rest on: Holtburg's
Archmage Cindrue (2304) sells the plain Wand (2472) at 270 (the pinned world SQL's create list; the ladder note §11 and the
corpus's Holtburg page are wrong), so the vendor floor needs no trip; the climber runs no loot today (`tools/lib/Climb.psm1`
passes no `--fight-loot`, so the resupply trip's gear phase never runs for her); `Winnie` holds one caster (the Training Wand
12748); a floor line must not enter `supplies.kit` (`GearKit.HasNoKit` would flip and the kit-less death's
`rearm=corpse/none` would become a kit trip); ACE refuses to drop an attuned piece (`Player_Inventory.cs:1389-1393`, :866-871
@95ef426d) and the Pathwarden pieces are Value 0, so "returned or dropped" is returned to Thorolf by his Give emotes, else kept.
Every number from the world data is read from the pinned world SQL (the zip `WorldSqlDump.cs` names; D28) and cited by row.

| Slice | Scope | Files (create / edit) | Acceptance | Size |
|---|---|---|---|---|
| a GearScore | a pure per-slot score from an appraisal against the ground and the character (`GearContext`: level, base skills, capacity, the rung's element, the ground's damage types, stubbed loudly as `TODO(m6-ground-damage-types)` until item 3's `m6-ground-fields`); casters (wieldable by ACE's check, the element bonus only on the rung's element, mana conversion, cantrips, mana hours), armour (the part's AL by damage type, coverage, burden against capacity), jewellery (cantrips); the attuned and bonded flags; `SelfEquipJudge` reads it; wield types 3-6 (`m5-self-equip-wield-type`); the element from the rung (`m5-self-equip-element`); a dat test of every profile's keep-aside names (`m5-keep-aside-spell-name`) | create `Mage/GearScore.cs`, `GearScoreTests.cs`; edit `SelfEquip.cs`, `KeepAsideRule.cs`, `SelfEquipTests.cs`, `KeepAsideRuleTests.cs` | `slice-check -MinTests <wt>+new -Steps login-check -Rerun` | Opus high, ~70 |
| c the caster's mana | `CasterManaRule` (pure): the held caster's hours left at its ManaRate, a refill due inside the horizon, the swap to a charged spare when out, the re-wield after a refill when its spells dropped (the mage half of `m4-gear-mana-reactivate`), the stone or charge as a floor want from a profile vendor (`m5-stone-short`); the Atlan wand's 500 mana in about 5.5 h as a test (`m6-atlan-mana-recharge`'s first half) | create `Mage/CasterManaRule.cs`, `CasterManaRuleTests.cs`; edit `ItemManaKeeper.cs`, its tests | the same | Sonnet, ~45 |
| b the gear floor and the equip pass | `GearFloor` (pure): casters held, the floor lines (the cheapest caster a profile vendor sells; a chest-covering robe when none is worn) from the floor level (the ladder's Academy rung's `move_on.level`, no constant), the purse check, the loud `no-caster` stop (`m5-no-caster`); the resupply trip: floor lines join the buy list beside the kit, never in it; the equip pass after the buys with check, act, check per wield (M5 D141), a and c wired into the gear phase; `holtburg-outskirts.json`: the Wand at Cindrue, her trade notes, Ecutha's robe row, a `loot` section | create `Mage/GearFloor.cs`, `GearFloorTests.cs`; edit `ResupplyStation.cs`, `ResupplyStation.Gear.cs`, `GearKit.cs`, `ResupplyStationTests.cs`, `GearKitTests.cs`, `profiles/holtburg-outskirts.json` | the same | Opus high, ~80 |
| d sell, return, notes | the sale never offers an attuned, Value-0 or retained piece; the return visit: an outgrown attuned piece given to its NPC from a `returns` table in the quest file (check: held and the NPC in reach; act: Give; check: gone and the reward arrived; else kept and named); the notes on the outskirts; a chest piece's burden from its appraisal (`m6-pathwarden-piece-burden`), the pieces' names from the SQL (`m6-pathwarden-item-names`) | create `Mage/GearReturn.cs`, `GearReturnTests.cs`; edit `ResupplyStation.cs`, `ResupplyStationTests.cs`, `ResupplyStationTests.Notes.cs`, `PathwardenStation.cs`, `quests/pathwarden.json` | the same | Sonnet, ~55 |
| e the climber's dress line | `casters=` on the autopilot's cycle line (a state read, not a summed tally; report-only, D27), the `no-caster` audit stop beside the caster audit, the trip due when the floor is short; the climber loots (`Climb.psm1`: `--fight-loot=on`, `-NoLoot` to turn it off) | edit `AutopilotScenario.cs`, `AutopilotScenario.FullAudit.cs`, `StartupAudit.cs`, `tools/lib/Climb.psm1`, their tests | the same | Sonnet, ~50 |
| D, R, F | the doc pass (docs/session.md: the score, the floor, the caster's mana, the returns; §9's item-2 rows closed or re-placed), the review, the fix slice | docs | `slice-check -Gate`; the live gate's lanes; the climber's probe | Haiku, Opus, Sonnet |

Order: a and c in parallel; b after both; d and e in parallel after b. `AutopilotScenario*.cs` and `StartupAudit.cs` are item 6's
(item 0 touched them): e's hunks are additive and named in §8. **The item's live proof:** `casters=2` on the cycle line of the
gate's autopilot lane (BSD Mage, built by its scenarios, D10) and of the climber's probe (a fresh `tools/climb.ps1`, D38: a loot
trip, the Wand bought at Cindrue by play, the equip pass's line); the M5 live gate's lanes green.

## 5. Gates and the live-gate rules

*The gate rules as written on 2026-11-01, which deferred to M5's, M4's and M3's plans. The plan's section 5 now states them in full.*

M5's §5 in full (the four-lane parallel gate, at most three Godot windows, the journeys judged by their done lines,
G-A as `slice-check -Gate`, fresh journey characters each gate, the autopilot lane after the mage's journey), with these
M6 changes:

1. **Branches and worktrees:** `m6/<item>`, `.claude/worktrees/m6-<item>-<slice>`; the merged item's worktrees and
   branches removed after its merge (D24).
2. **The checkpoint after every wave** (M5 D17's shape): the wave's last lead writes the spend per item against §3, the
   DoD items met, the rates measured, the frames, and pings the owner; nothing is cut or started until the owner answers.
3. **The climber's runs (D25):** `Winnie` runs alone on the `test` account after the gate's lanes, never beside BSD
   Mage (one character per account in the world); a climb is judged on its `[ladder]` line, report-only in its first
   gate (D27), judged from the next item's gate: `granted=0` as a fact, the level reached, the rung, deaths recovered.
4. **The ladder's gates (A-E, the spec DoD 12, 15-18):** each alone on the machine, the display held on (the gate holds
   it itself), the backend under the lead, the Godot play host at 800x600 unless the gate's row says otherwise, looting
   on (M5 D155), recording off, the `[soak]` line and `tools/soak-watch.ps1`; a frame every 30 minutes checked for held
   items and models before it is shown; at most one re-run after a fix, then the numbers into §8 and the owner asked.
   Every gate's log goes to the optimizer's clerk (§2.1).
5. **The proof of 80-126 (D19):** gate D (the Holding: the first trip, the 10-hour soak at 80, 6 hours at 100), gate E
   (the round at 100), the rates file's measured rows, and the standing job (D15): the whole climb on the owner's
   machine after gate D, read daily; its result is M7's, its first week is evidence for M6's audit.
6. **Rounds, not marathons:** at most three live rounds per item, then the lead stops, writes the numbers into §8 and
   asks the owner.
7. **The owner's eye on every frame:** the lead checks held items and models before sending and says what is a
   placeholder; the frames that could serve the hero are copied to `cache/m6/hero/` (D29).

## 6. The rules and the process

*The process as written on 2026-11-01. The plan's section 6 now states it in full.*

The rules are CLAUDE.md, "Hard rules" and "Rules for agent sessions"; a brief cites them and restates nothing. The
templates are M5's (`cache/m5-prompt-templates.md`, T1-T7), copied by item 0's lead to `cache/m6-prompt-templates.md`
with the names changed and the rules block compared with CLAUDE.md's. The process decisions are M3's P1-P8 with M4's
and M5's amendments (the checkpoint after every wave, a planned research phase per item, the roadmap line at every
transition, frames judged solo, the away protocol: one go-ahead per item). Two rules are M6's own, from the spec's §4:
a rung-, ground- or quest-specific fact is a profile value, and a lead refuses a slice that adds one as a constant;
every number a profile or plan carries from the corpus has its SELECT or its cited dat read (D28).

T1 (the item lead prompt, with its settings table) is written by each lead for the next item into `cache/m6/<n>/`
before it ends. The local model's jobs (§2.2) are written from `cache/local-model/prompts/_rules.txt`.

## 7. Decisions

*The closed decisions: one-off process calls (a budget, a schedule, who runs a round, a checkpoint's answer) whose rows in the plan now read "closed". Each row is as it stood. Every other decision is in the plan.*

| # | Question | Blocks | Decided |
|---|---|---|---|
| D2 | The size | §3 | **Two meter weeks, checkpoint 3 at the boundary** (2026-10-27); nothing cut |
| D16 | When item 0 starts | item 0 | **Now** (the owner, 2026-11-01 12:24 UTC): item 0 runs in the current meter week's remainder (82% used at planning, the week resetting 2026-11-02 09:59 UTC); week 1's 32% then starts with item 0 done or under way |
| D21 | M5's leftover rows | §9 | **Placed by name in §9**: M6 items, M7 or closed with evidence; the close candidates judged in §9.1's sweep (D32), the tag edits landed by item 0 |
| D22 | The budget | every item | **52.5% build plus 1.5% contingency over two meter weeks** (week 1 32%, week 2 20.5%), about 2% planning before; each week under the 45% stop line; a lead asks at +20% of its share |
| D31 | CLAUDE.md | item 0 | **Item 0's doc pass adds `Winnie` (D7) to the accounts rule and points the milestone paragraph at this plan**; no network exception (D14) |
| D32 | The local model's jobs | §2.2, §9, item 0 | **The owner, 2026-11-01 about 14:00 UTC: the local model runs only LM2, then LM1; LM4 and LM3 will not run.** The §9 sweep is done by Claude (the planner, §9.1), and LM3's measures are pulled by a Claude agent with a read-only script over the long-run log (or the three rows left to item 11). The planner pulled them (§8, `cache/m6/longrun-measures/`). Item 0's slice lm is dropped; LM5-LM8 are not written, their work falls to Claude (§2.2) |
| D33 | Item 0's live climb when the autopilot cannot fight outdoors | item 0, item 3 | **Build it all in item 0** (the owner, 2026-11-01 about 15:59 UTC): slice a4 found the fight walks dungeons only (`FightOptions.GroundError`, `GroundTour`'s storeys), no buff profile for `Winnie`, no walk home for a mage without Lifestone Recall and a belt profile without vendors or supplies; the owner chose to add the slices (the mage's outdoor fight, Winnie's wiring, the belt's data, the Academy's steps) and keep the live 1-to-10 climb in item 0, over the share: item 0 about 6.5% against 4.5% (M3 D5's +20% asked and answered) |
| D35 | Item 0's share past D33's 6.5% | item 0 | **Finish it all** (the owner, 2026-11-01 about 17:37 UTC, asked at 6% spent with the Academy two-thirds done by play): the Academy by play, the review, the gate's lanes and the live 1-to-10 climb stay in item 0, about 9-10% of the week (the meter about 95% before the 2026-11-02 10:00 UTC reset) |
| D36 | Item 0's DoD 2 loopback line in its first gate (the review's 0-R2) | item 0 | **A fact in item 0's own gate** (the lead, under the away protocol): `AcademyChestLiveTests`' `academy_done=yes pathwarden_done=yes trinket_worn=yes granted=0 place=0 recovery_place=0` is the item's named check (§4.1, DoD 2), so it is judged in item 0's gate as M5 D19 judged `godot_errors=0`; every other new field (the `[ladder]` and `[climb]` lines, the climber verdict's level) stays report-only (D27). The class lives in its own gate area `m6-climber` (F5), so another item's change does not select the ten-minute Academy run |
| D38 | Item 2's climber proof when the existing `Winnie` stands at a pending rung | item 2 | **A fresh climb, not `-SkipCreate`** (item 2's lead, under the away protocol, 2026-11-02 17:10 UTC; the owner may overrule): the existing `Winnie` is level 10, where the ladder's rung is the Burrow, pending item 3's profile, so the level up job stops at once (`rung-pending:burrow`, `AutopilotScenario.Ladder.cs:164-166`) and no loot trip can run. Item 2's live proof is `tools/climb.ps1` re-creating her by the D7 pattern (M4 D44/D45: the new copy purges the old) and climbing from 1 with looting on (slice e): from level 5 (the Academy rung's `move_on.level`) her first loot trip buys the floor's Wand at Cindrue and the equip pass prints `casters=2`; never granted (D10, D34). Item 1's `-SkipCreate` probe meets the same stop |
| D42 | Item 1's live proof | item 1 | **The climber learns Flame Bolt II at Holtburg's scrivener by play** (item 1's lead, under the away protocol, 2026-11-02; the owner may overrule): by D41 her next level is II (War Magic 106 buffed at level 10: II at 0.980, III at 0.60), sold by Holtburg's Apprentice Scrivener (20216, the scroll 5998) on foot; the proof is a fresh `tools/climb.ps1` (as item 2's D38: the existing `Winnie` at level 10 stands at the pending Burrow rung) with the credits trained and the experience spent at the level-ups, `learned=` and `scrolls_bought=` on the `[ladder]` line, `granted=0`. One fresh climb on a tree with items 1 and 2 merged may serve both items' proofs if the timing allows (agreed through `cache/m6/<n>/notes.md`) |
| D45 | Item 1's share past D22's +20% line | item 1 | **Finish it** (the owner, 2026-11-02 about 20:55 UTC, asked by item 1's lead at the meter's 17% with both items' code merged on m6/1): item 1 finishes its fix of the loopbacks' Throwaway reset, its live window (the loopbacks, the gate's lanes, the fresh climb of D42), the record and the merge, about 1.5-2% more. The meter went from 1% to 17% while items 1 and 2 ran together (7.5% planned); the lead had not read it between 17:50 and 20:50 UTC, so the +20% line passed unasked |
| D47 | Item 3 after checkpoint 1 | items 3, 4; the cut line | **Start item 3 as planned** (the owner, 2026-11-03, at checkpoint 1's report): item 3 runs under its own lead with its 4% share; the cut line of D3 (the Holding's profile and read, item 11) is decided at checkpoint 2 with items 3 and 4's measured spend. The meter read 24% of the week at 2026-11-04 00:30 UTC (items 1 and 2 about 23 points against 7.5% planned, mostly live rounds), so item 3 plans its live rounds before it starts them and reads the meter at every slice |
| D49 | The Holding's 30-minute read (DoD 6) | item 3; items 11 | **BSD Mage on `test`, headless `--scenario=fight --fight-ground=tusker-holding --fight-kills=0 --fight-minutes=30`** (item 3's lead, under the away protocol, 2026-11-04; the owner may overrule): the headless fight host runs BSD Mage only, and BSD Mage is levelled only by its build and the loops' kills (a 30-minute fight is a loop's kills), never Winnie (D10, D34). BSD Mage reads level 127 (the gate's re-create, `level=127`), so the read is an upper bound for the 75-126 band, not a level-80 read; the climber's own read at the Holding is gate D's (item 11). The Holding's walk keeps to the east half of its upper level (54 of 184 slots: the west half lies past the pit 0x5B4802A9 that only a jump crosses, item 4's finding, and the lower level is joined by no cell portal), so the read is judged per hunted slot (the review's 3-R11) |
| D52 | Item 4's share past the +20% line | item 4 | **Finish it** (checkpoint 1's session under the owner's delegation of 2026-11-04 to push the project toward completion, about 05:00 UTC, asked by item 4's lead with the meter at 32%): item 4 finishes its live fix, the re-draft agreed with item 3, the live rounds, the record and the merge, about 5-5.5% of the week in all against its 4%; the conditions: stop and report if the total would pass 6% (the meter about 35-36% with nothing else big running), and at most the planned three live rounds |
| D61 | Item 5's share past the +20% line | items 5, 6, 7 | **Finish item 5** (the coordinator, under the owner's delegation, 2026-11-04 about 15:05 UTC; the meter at 38%): stop and report if the total would pass 6.5% of the week (the meter about 40.5%); at most three live rounds, planned first, with the gate's round and the loopbacks joined where possible; a live failure that reproduces on master, or is not item 5's change, becomes a named TODO placed in item 7, not a fix round; the doc pass on Haiku. Checkpoint 2's report gives the week's arithmetic and the options (the D3 cut; hold item 7 or 6 until the reset of 2026-11-09 10:00 UTC; or both) |
| D66 | `m4-autobuff-key-unwired`: close or wire | item 6 | **Closed on the evidence:** `RebuffDriverHost.WireKey` (RebuffDriverHost.cs 134-143) is installed by `PlayMode.cs` 286, so Pause reaches the auto-buff toggle in the play host; a host without the rebuff driver gets the logged warning, which now names it. Section 9.1's row and the close-candidate text are corrected (the lead, under the away protocol, 2026-11-04; the owner may overrule) |
| D109 | The deaths of 05:01 and 05:53 UTC count | item 7; D103, D108 | **She could fight, so both deaths count toward the hold: four hard buff lines took 176 mana to 8 in a lull, then she stood dry until a lone tusker finished her.** Slice BE's rule (D110) answers the cause (the lead, 2026-11-07) |
| D121 | The long round plays Qwinnie | item 8; D7, D25, D119 | **The long round plays Qwinnie, not Winnie, for at least 24 hours, with the local model watching through the MCP and sending no orders; the autopilot still does all the playing, so the round's proof list and the baseline for stage 3 of D119 stand, and stage 3's comparisons use Qwinnie too, because the full spell formula depends on the account name** (the owner's ruling, 2026-11-09: use the Qwinnie account instead of the Winnie account, to test the game and the model-driven part of the MCP properly). The round runs from a branch of item 8's tip with `m6/avatar` merged in |

## 8. As run

*The as-run record, by item, to 2026-11-13. New entries are appended at the end of this section.*

**Planning, D32 (2026-11-01).** The long run's measures (`cache/m6/longrun-measures/`, a Sonnet agent's read-only
script over the three logs; `SUMMARY.md`; the planner checked five figures at their lines): 10.13 h, 1,910 kills
(188.6 an hour), 5.59 M XP an hour at level 82-84, 0 deaths, 13 trips; a batch line 1.94 s median (2.40 max), 0 lapses;
the leave bound of 120 s never hit (worst 17.7 s); sell trips 77-130 s (median 83 s); walking 12.6% to 27.3% (402 of
573 legs were cancelled and log no seconds); the mana dance 4.9% of fight time. Its findings are new rows of §9
(`m6-buff-recovery-batch`, `m6-trip-mean-empty`, `m6-trip-mean-resume`, `m6-walk-cancel-seconds`); the den row seeds
`cache/m6/rates.md` in item 0. The §9 sweep is §9.1. (Each lead appends its item's record below.)

**Item 0, W0 (2026-11-01 15:22-15:29 UTC; read-only SELECTs on this server's `ace_world` through
`server\runtime\mariadb-ace.cnf`, the database alone started and stopped by the lead; the rows kept in
`cache/m6/0/sel-*.tsv`).** The spec's §5.7 list:
- *Generators and slots* (`landblock_instance`, the linked children): the Burrow 0x5748 42 Female Tuskers (37 of 236,
  5 of 22589), the Lodge 0x5749 57 Male (53 + 4), the Cave 0x5B46 81 Crimsonbacks, the Cavern 0x5C43 63 Goldenbacks, the
  Temple 20-40 0x5D43 59 Minions (40 of 22512, 19 of 22511) + 49 Goldenbacks + 36 Crimsonbacks + the statue, the Abode
  0x5C45 121 Redeemers, the Habitat 0x5B47 57 Liberators, the Quarters 0x5B4A 79 Slaves, the Temple 40+ 0x5C4A 49 Guards,
  59 Worshippers, 36 Slaves and the statue, the Barracks 0x5A48 54 Guards, the Holding 0x5B48 184 Rampagers (136 + 44 +
  4); each behind one Linkable Monster Generator of 5 minutes (wcid 7924), the Lodge's of 4 (7932). All match §5.2.
- *Stats* (`weenie_properties_*`; health is ACE's `CreatureVital.MaxValue` = start + ranks + the attribute part,
  `CreatureVital.cs:104-131`; the skills add the attribute part in `CreatureSkill.Current`, `CreatureSkill.cs:154-163`):
  Rampager L100, 80,000 XP, Strength 230, Endurance 310, Focus 80, Self 70, health 435 (280 + 155: the corpus's 590 is
  wrong; the spec §5.3 amended), Magic Defense 230 at start (about 251 with Focus and Self); Slave L80, 30,000, health
  400, Magic Defense 200; Redeemer L60, 17,500, health 250, Magic Defense 155 (the Liberator 187); Minion L40, 7,000,
  health 90, Magic Defense 80 and 100 (the two kinds; resistances 1.0 all). The tuskers take fire at 1.0, cold 0.75,
  pierce 1.0, slash 0.5 (`float` 64-71). Rows: `sel-creatures.tsv`.
- *Portal gates* (MinLevel, `int` 86): the Burrow none, the Lodge 5, the Cave 12, the Cavern 15, the Temple 20-40 20 to
  40 (MaxLevel 40), the Abode 20, the Habitat 25, the Quarters 30, the Barracks 40, the Temple 40+ 40, the Holding 60;
  the Holding's portal stands on the island's surface (0xEA7B). All match.
- *Scarab sellers*: Fort Tethana's Zisaha (2314) sells Pyreal (690, base value 1,000) and Platinum (8897, 10,000)
  Scarabs, with 28 other archmages (Neydisa's Philomon 5646 among them; the relay's seven all hold them); Diamond Scarabs
  (7299) only from Jeeves (6826) in the Advocate Dungeon: no player shop (D12 stands).
- *Scriveners*: no vendor sells a level VII scroll; the Grand Master Scriveners (Creature 131 VI scrolls, Life 55, War
  35 with Flame Bolt VI, Item 24) stand at six towns including Stonehold (0x64D5) and Fort Tethana (0x2581), and a
  second set by the Destroyed Portal to Eastwatch (0x49F0).
- *Brighteyes* (22642): the tusk table of the strategy exactly (Female 100,000 to Rampager 8,000,000; Armored 3.5 M,
  Silver 5 M, Plated 6.5 M), each with a title and an Aphus Lassel Portal Gem (22729); her Give emotes stamp no quest.
  Each tusk is a contained item (always dropped) of its dungeon's four or five named variants (the Female tusk 22423 from
  22589, the Rampager tusk 22429 from 22599); the Armored, Plated and Silver holders stand in the Tusker Armory 0x5948, the
  Tusker Tunnels 0x5D45 and the Tusker Pits 0x5A4A, not where the spec's §5.4 put them (amended; items 3 and 5).
- *The Academy and the chest*: Pathwarden Thorolf (33596): talk stamps PathwardenFound1111; the Pathwarden Token (33613)
  given gives the Pathwarden Supply Key (33608) and stamps PathwardenComplete. The Aluvian Pathwarden Chest (33609)
  generates one each of the Pathwarden Trinket 41513, a Great Mana Stone 4616, the Plate Hauberk, Leggings, Robe 40439,
  Sollerets, Gauntlets and Helm. The Academy's stamps: RecruitSent, ApplicationGiven, CallingStoneGiven (the Calling
  Stone 5084), AcademyTokenGiven, AreaCAcademyComplete, the Leggings/Cap/Gauntlets pick-ups (`sel-academy.tsv`). This
  server has `quest_info_enabled` false (`/myquests` is off).

**Item 0, the rest of W0.** The local model: no LM2 or LM1 output folder exists yet (`cache/local-model/` holds only
`prompts/`), so nothing is verified and nothing lands (§2.2); the jobs stay the owner's. The long run's measures:
`m5-run-payback-live` is closed (5.59 M XP an hour, walking 12.6-27.3%; `RunPayback.Soak`'s 0.27 and 5.7 M stand) and the
den row is in `cache/m6/rates.md`. The templates are `cache/m6-prompt-templates.md` (M5's with the names changed; the
rules block matches CLAUDE.md, the M6 lines in `cache/m6/0/rules-block.txt` until the doc pass lands D31).

**Item 0, as run (2026-11-01 15:20 to about 23:30 UTC; the lead's notes `cache/m6/0/notes.md`).** What changed from §4.1's
table: the slices a1, a2, a4, t and the tag edits ran as planned (a4 on Opus, not Sonnet: the readiness map was design
work); a3 split into a3a (the template, Winnie's re-create, the Pathwarden) and a3b (the Academy by play); a4's map found
the autopilot fought dungeons only, so the owner kept the live climb in item 0 (D33) and the item added a5 (the mage's
outdoor fight), a6 (Winnie's host wiring, the way home on foot), belt (the outskirts profile `holtburg-outskirts`) and
the fixes F1-F8; D34 took Alchemy out (the planner relayed the owner); D35 raised the share at 6% spent; D36 made the
DoD 2 loopback line a fact of this gate; D37 (the lead) sends the climber through the tutorial's own skip, because the
Academy's full route needs the Sentry's and the hive's ramps that the room graph refuses (item 4). Two doc passes; one
Opus review (0 blockers, 5 should-fix fixed by F5, 7 nits to §9).

The agent size table (tokens of context at the end, calls): tags Haiku 103K 18; a1 Opus 177K 45; t Sonnet 145K 41; a2
Opus 183K 43; a4 Opus 227K 80; a3a Sonnet 315K 99; belt Sonnet 289K 86; a6 Sonnet 333K 119; a5 Opus 295K 108; F1 Sonnet
208K 61; F2 Sonnet 262K 92; a3b Opus 332K 122; F3 Sonnet 268K 84; doc Haiku 248K 34; F4 and F4b Sonnet 254K 80; review
Opus 270K 84; F5 Sonnet 295K 99; F6 Opus 294K 87; F7 Sonnet 173K 39; F8 Sonnet 303K 113; doc2 Haiku 188K 36. Over the
300K line: a3a, a6, a3b and F8 (each ran into the live findings of its slice; none was cut mid-edit).

The live rounds (the lead's backend; the owner allowed the mod-only install in the chat when the safety check refused
it): one `-ModOnly` install from the item worktree (Winnie in the purge rules; DLL 89a53315...); nine rounds of
`AcademyChestLiveTests` (rounds 1-8 found the talk stamp, the wear plan, the stamp's delay, the Academy exit fixture's
teleports, the corpse's reach, the touch portal, the library door, the leather cap's floor; round 9 green:
`academy_done=yes` by the skip, level 1 to 5 by its 11,000 XP, `pathwarden_done=yes trinket_worn=yes worn=3/4 blocked=1`,
the climber `cheat_free=yes level=6 granted=0 place=0 recovery_place=0`); eight climb probes (`tools/climb.ps1`), the
eighth the first full 20 minutes: level 6 to 7, 16 kills (46 an hour), 48,261 XP an hour, 2.3 casts a kill, 0 deaths,
walking 835 of 1,243 s (her burden: Strength 10, capacity 1,500). G-A: build 0 warnings, 11,862 default (one load flake,
`CollisionStreamerCorridorTests`, passed 3 of 3 alone), 805 exhaustive. The live gate: round 1 3,732 s, every lane and
solo step green but the mage's journey (the trip's Primary Portal Recall refused with 0x042C TargetNotAcquired; the den
path is unchanged by the item) and the archer's (harm-heal: a Tusker Crimsonback in reach, `m5-station-defend`); round 2
reran both with no code change: mage 12/12, archer 10/10 (flakes, recorded); frames at most 33.8 ms; the autopilot lane
95 kills. The evening climb (21:10-22:42 UTC, `tools/climb.ps1 -Minutes 180 -TargetLevel 10`, alone on the machine, the display held): a fresh `Winnie` from level 1 to 10 unattended in 92.2 minutes: the creation `fresh=recreated purged=1 granted=0 template=ok`, the Academy by the skip and the Pathwarden to level 6 (`cheat_free=yes granted=0 place=0 recovery_place=0`), then the level up job on the outskirts from 6 to 10: 58 kills, 38 an hour (under the report-only floor 45), 40,185 XP an hour, 2.2 casts a kill (ceiling 4.9), 0 deaths, `granted=0`, walking 4,928 of 5,426 s (91%: Strength 10 at about 113% burden and the cell tour; the rates file's outskirts row names it a finding, item 1's Strength and item 3's outskirts pass). The `[ladder]` line is report-only (D27); `granted=0` is judged as a fact from the next item's gate. The item-end check (`slice-check -Smoke`, the wave's last item): build 0 warnings, 11,878
default, 805 exhaustive, every Godot step green with godot_errors=0 but `offline-player-checks`' cellar walk in first person
(the known `m5-offline-walkcheck-rate` flake, item 4), which passed 10/10 on its one rerun. Merged to master 438ac62e;
the baseline 11,878 default and 805 exhaustive (daecead2); the m6/0 worktrees and branches removed (D24). Spend by the
meter: 85% at the start, 96% at the end: about 11% of the week, against 4.5% planned, 6.5% by D33 and 9-10% by D35 (the
last percent: the climb probes' fixes after D35).

**Item 2, as run (2026-11-02 16:07 to about 21:00 UTC; the lead's notes `cache/m6/2/notes.md`).** What changed from §4.3's
table: the slices ran as planned (a and c in parallel, b, then d and e in parallel), then one Opus review (0 blockers, 5
should-fix, 10 nits; `cache/m6/2/review.md`), the fix slice F (2-R1's loot-off half, R2, R3, R5, R6, R15; R4 in part:
no Pathwarden rig, the live chest round proved the burden read) and one Haiku doc pass. 2-R1's other half (a kit with two
wielded casters) was not built: the gate showed `BSD Mage`'s kit already reads `casters=2` (the wielded Wand and the
pack spare). The lead's planned 15-minute `BSD Mage` run with loot on was dropped for that reason. D38 (the lead) made
the climber's proof a fresh climb, because the existing `Winnie` stood at the pending Burrow rung. The lead added item 1's
`KeepScroll` hook to `MageLootRules` (a7769b9c); its sale half (`SaleItems` skips a kept scroll, 1-R2) is item 1's after
this merge.

The agent size table (tokens of context at the end, calls): map Opus 260K 111; a Opus 280K 78; c Sonnet 155K 34; b Opus
340K 129; e Sonnet 243K 74; d Sonnet 325K 119; review Opus 253K 64; F Sonnet 258K 88; doc Haiku 182K 30. Over the 300K
line: b and d (no cut mid-edit).

G-A on m6/2 (18:02 UTC): build 0 warnings, 11,999 default in the worktree (+121 on the baseline's 11,878), 805
exhaustive. No mod install. The live rounds (the lead's backend, 18:02-20:46 UTC; three rounds):
- The gate, round 1 (4,063 s): 18 of 20 steps green. The autopilot lane's `BSD Mage` read `casters=2` on all six
  cycle lines, `granted=0`, with no forced floor trip (loot off). The loopbacks passed (19 + 1 + 8, one skip). Two
  steps failed. The mage's journey failed its den fight: 300 s and 19 kills of 3, but one storey of 2, every walk to
  the second storey broken off by a tusker in range; den population, not this item's code. One throwaway frame read
  77.1 ms (contention).
- Round 2 (1,063 s) reran both with no code change: mage 12/12, throwaway 3 of 3 clean.
- The fresh climb (19:29-20:46 UTC, `tools/climb.ps1 -Minutes 75 -TargetLevel 10 -NoBuild`):
  - The creation, the skip and the Pathwarden read `cheat_free=yes level=6 granted=0`. The chest's burden gate took the
    trinket and the robe, left the sollerets and gauntlets (2,720 of 1,500), and the robe's coverage shed the starter
    boots and coat.
  - On the level up job's first trip the floor read `1 caster(s) held, 2 wanted`, and Winnie bought the Wand at
    Archmage Cindrue for 270 by play. The equip pass read `worn=0 replaced=0 casters=2 refused=0`, and the cycle line
    read `casters=2`.
  - Level 6 to 9 in 77 minutes: 45 kills (36 an hour, under the report-only floor 45), 37,334 XP an hour, 2.3 casts a
    kill, 0 deaths, `granted=0`, walking 4,017 of 4,532 s (89%). The same shape as item 0's loot-off climb (38 an hour,
    91% walking), so looting and dressing cost no rate. A looted Sceptre made `casters=3` at the end.
  - No second trip came in the 72 minutes after the first, so no looted piece reached an equip pass. The experience was
    spent only on that trip (22,323): the spend at each level-up is item 1's (`LevelUpSpend`, not on m6/2).
  - The level up job began with a weapon wielded, not the Training Wand. The bind's tie was refused once, and the
    recovery wielded the wand (both new rows of §9).

The owner's question in the window (spending experience between level-ups) was asked and withdrawn in chat: a spend at
each level-up stays the rule. Spend by the meter: 1% at the start (16:07 UTC), 17% at the end (20:47 UTC), against
3.5% planned. The 17% holds both items' leads and agents, and every other session on the account (the per-model Fable
meter read 20%), so item 2's own share is not separable. The lead reported it to the owner at the merge.

**Item 1, as run (2026-11-02 16:07 UTC to 2026-11-03 about 05:45 UTC; the lead's notes `cache/m6/1/notes.md`).** What changed from §4.2's
table: the read-only readiness map, then the slices a (the spell plan), f (the picker by band) and g (the constants and
`AccountFormula`), b (the credits and the spend), c (the scriveners and the learn trip), h1 and h2 (the account into the
fight, vitals, heal and logistics floors; D43's order), w (the host wiring of the account), e (the scroll keep rule) and d
(the buy-trip), as planned with h and w split out of b and c; one Opus review (0 blockers, 6 should-fix, 7 nits;
`cache/m6/1/review.md`), the fix slice F (1-R1, 1-R2's own half, R3, R4 as D44, R6, R8, R9, R11, R13; R12 left: `Identify`
always returns a handle) and one Haiku doc pass. After item 2's merge (master d288cfa9): F2 (the merge of master; the
`KeepScroll` hook wired into the fight's loot rules, so the sale skips a kept scroll through `SaleMemory.Shared.KeptAside`
and 1-R2's sale half closes; `m5-platinum-stock`'s texts in `GearKit` and `MageKitTests` re-tagged `m6-buy-trip-autopilot`).
`GearKit.cs:470`'s kit list stays on the foci formula (`m6-kit-account-formula`, item 3: the den's mage holds every focus,
so nothing changes today). The live window added four lead slices: L (Opus, worktree `m6-1-l`: the loopbacks' Throwaway
reset, delete then purge from `Lifestone Tools`, with ACE's 0x6 hold waited out, and a non-fresh build), L2 (the buy-trip's
teleport lands at the seller's place and checks his landblock; the resupply's home is the lifestone's landblock or a home
vendor's; the scrivener loopback stands at Fort Tethana's Grand Master of War 20224), L3 (a walk between rooms of two
landblocks goes out to the lifestone first, when the lifestone is within one landblock of the goal) and L4 (the Holtburg
scriveners' stops in the catalog: the Life and Creature apprentices and the Journeyman of War on the clear floor before
their counters, 20216 on the street under his balcony; `HoltburgScrivenerWalkDatTests`). D45 (the owner) finished the item
past its share; the owner chose the L4 fix and a third climb over merging without it (2026-11-03).

The agent size table (tokens of context at the end, calls): map Opus 269K 102; a Opus 324K 96; f Opus 352K 133; g Sonnet
204K 52; b Opus 364K 106; c Opus 390K 129; h1 Sonnet 222K 70; h2 Sonnet 187K 49; w Sonnet (not read); e Sonnet 189K 49; d
Opus 376K 136; review Opus 310K 96; doc Haiku 228K 38; F Sonnet 305K 99; L Opus (not read); F2, L2, L3 and L4 the lead.
Over the 300K line: a, f, b, c, d, review and F (no cut mid-edit).

G-A on m6/1 (6089baee, 18:5x UTC): build 0 warnings, 11,968 default. After the merge of master and the live fixes: 12,109
default (dda9c7b0); at the merge 12,111 default and 809 exhaustive (the stop-tag edits; the baseline written 12,109 and 809, a fresh worktree reading the NetFixtureTests pair 2 fewer). No mod install. The live rounds (the lead's backend, 2026-11-02 20:47 to 2026-11-03
05:45 UTC):
- The loopbacks (four rounds). Round 1 failed in setup (the Throwaway's self-purge refused, then ACE's Delete 0x6 while
  it was still online): slice L. Round 2: the Fort Tethana walks from the lifestone 0x2780 to the shops in 0x2581 and
  0x2481 failed `no path: no-tile` (a leg plans only over the tiles round its start, `m6-walk-goal-tile`, item 4) and the
  recovery recall had no caster: L2. Round 3: the scrivener class failed "not at the home": L2's home rule. Round 4
  green: `learn_vi: level=67 plan_band=quarters skill=298 bought=1 learned=1 place=1 granted=4` (50,000 pyreals; ACE:
  "You learn the Flame Bolt VI spell.") and `buy_trip: scarab=Pyreal_Scarab town=Fort_Tethana vendor=2314 want=400
  bought=400 price=1800 purse_before=735000 purse_after=15000 travel=budgeted-teleport ok=yes`; the reset read `waits=0`
  and `waits=1` (the 0x6 wait fired once and recovered).
- Climb 1 (21:14 UTC, stopped by the lead after 6 minutes of the level up job): the creation `fresh=recreated purged=1
  granted=0`, the Academy skip to level 6 `cheat_free=yes`; the credits trained Creature Enchantment at level 6 (D43); the
  Strength floor raised 10 to 13 (burden 1,864 of 1,500); a spend line at each level-up. The first learn trip failed: the
  healer's room 0xA9B40111 to the Life apprentice's 0xA9B30102 (two landblocks' rooms): L3.
- Climb 2 (21:24-22:51 UTC, 87.8 minutes): the way out walked (165 m); level 6 to 10, 58 kills, 0 deaths, `granted=0`,
  `casters=2`; 42,141 XP an hour over the job (52,270 in its last cycle, 50 kills an hour against the floor 45), 1.7 to 2.1
  casts a kill, walking 4,559 of 5,178 s. Flame Bolt II came due at level 6 (War Magic 106, chance 0.981) and was bought
  at 20216 for 250 and learned on the fourth trip (22:15 UTC), once he had been seen: trips 1 to 3 walked to his catalog
  point on the balcony and were refused, and the Life and Creature walks were refused at their counters by the physics
  pre-check: L4.
- Climb 3 (2026-11-03 03:49-04:22 UTC, 32.7 minutes, L4): D42 met on the first trip: at level 6, unseen, the walk to the
  street under the balcony arrived (167.5 m) and Winnie bought Flame Bolt II (5998) at 20216 for 250 pyreals and learned
  it (ACE: "You learn the Flame Bolt II spell."), `granted=0 place=0 recovery_place=0`, level 6 to 7, 13 kills, 0 deaths.
  The Life and Creature walks now pass the pre-check but stall 5.5 m before the shop's front door 0x7A9B3005: the
  Scrivener of Item Magic 0x7A9B301B stands in the door's lane, her body 0.96 m from Winnie's (two body radii), and the
  planner does not avoid an NPC's body (`m6-npc-in-door-lane`, item 4). Fire Vulnerability Other I and the Creature I
  lines stay unbought in Holtburg; the upper floor's Life and Creature II and up have no walk (`m6-holtburg-upper-floor`,
  item 4).
- The gate: round 1, 2026-11-03 04:23-05:32 UTC, `cache/gate/m6-1-g`, the lead's backend kept up: every lane PASS: `test` (the re-create `fresh=recreated purged=1`, the core loopbacks 19 passed 0 failed 1 skipped, `journey-mage` 12/12 `granted=0`, `autopilot-mage` `cycles=2 kills=56 deaths=1 trips=1 granted=0 interrupted=1 resumed=1`), `test-melee` 9/9, `test-archer` 10/10 and its loopback, `test-tools`' loopback 8/0, `live-phase-b`, the leak scan; `done ok=false` on the solo `login` alone by the three-run rule (frame-judge-2's Enter-to-walk frame 88.4 ms over 75; login-check and the Throwaway's frames one run over 50 each, flagged). Frame time only, rerun once by the rule: round 2 (`-Steps frame-judge`, 05:33-05:39 UTC, `cache/gate/m6-1-g-r2`) `done ok=true`, `login` 3 of 3 clean (the longest 26.3 ms), `login-check` one run at 53.2 flagged, not failed.

Spend by the meter: 1% at the start (16:07 UTC, both items), 17% at 20:51 UTC (items 1 and 2 together, against 7.5%
planned; the lead had not read the meter between 17:50 and 20:50 UTC, so D22's +20% line passed unasked: D45), 19% at the
owner's choice of L4, 24% at the end (05:40 UTC; the week resets 2026-11-09 09:59 UTC): items 1 and 2 together about 23 points of the week against 7.5% planned, most of it in the live rounds (four loopback rounds, three climbs, a gate of 69 minutes) and the slices over the 300K line at the end. Flakes seen: `J4JourneyHostTests.The_mages_journey_over_the_stand_in_session...`
once in a group run (passed alone and in the group rerun), `SoakLineTests.The_tallies_read_n_a...` (an allocation bound)
once, `PathPlannerTests.A_one_kilometre_plan...` once under load: Timing candidates for item 6.

**Item 3, as run (2026-11-04 00:27 to 04:15 UTC; the lead's notes `cache/m6/3/notes.md`).** What changed from
section 3's row: the fields slice a1 was merged to master first (b3ed89de, 00:50 UTC) so item 4 could start beside the
profiles; then a2 (the readers) beside p1 (Burrow, Lodge, Cave, the Temple 20-40), then p2 (the Abode, Quarters,
Holding) beside p3 (the alternates the ladder names: the Cavern, the Habitat, the Barracks), one Opus review (1 blocker, 10
should-fix, 5 nits; `cache/m6/3/review.md`), the fix slices F1 (3-R1 the bare kit for a kit-less ground, R2 the Temple
20-40 rung ends at its gate's MaxLevel 40 and the Abode starts at 41, R3 the `rung-unfightable:<rung>` stop and the cave
rung on the Cavern, R4 the gap skips reported as skips, R10 narrowed) and F3 (the account formula's components beside the
foci formula's in the nine climber dungeons, `TODO(m6-dungeon-account-formula)` closed), and one Haiku doc pass (R5-R9,
the nits). D48 (Holtburg the island grounds' home and shop) and D49 (the read on BSD Mage) are the lead's. Hills
Citadel (D13) has no profile: a pending alternate of the temple-20-40 rung, placed in item 10 for the owner's answer
(`TODO(m6-hills-citadel)`, with the lightning line `TODO(m6-fight-element-line)`). With item 4's lead (by message): item 3
merged first; item 4's room-graph change (floor crossings joined, a sill over the step-up refused, the pits) re-drafts the
ten tusker profiles at its merge of master, removes the named skips, swaps the cave rung back (`TODO(m6-cave-rung-swap)`).

The profiles (the pinned world SQL through GroundDraft, every count against W0, all equal; Magic Defense is ACE's current
value, the W0 rows' bare skill plus (Focus + Self) / 7): the Burrow 42 slots, no gate, L15 95 health; the Lodge 57, gate 5,
L20 100; the Cave 81, gate 12, L30 110 (its walk reached 3 cells on m6/3's graph); the Temple 20-40 145 (59 Minions L40,
22512 kill-first: it casts; 49 Goldenbacks and 36 Crimsonbacks L30), gate 20 to 40; the Abode 121 Redeemers L60 250, gate
20; the Quarters 79 Slaves L80 400, gate 30; the Holding 184 Rampagers L100 435, Magic Defense 251, gate 60; the Cavern 63
L30, gate 15; the Habitat 57 Liberators L60, gate 25; the Barracks 54 Guards L80, gate 40, its 10 Magic traps (Nullify All
Magic Other) six avoid regions. The Burrow, Lodge, Cave and the Abode/Holding layout are NoRecall (no tie); the Temple
20-40 is tieable. The den's Guard corrected to 400 health and the Slave and Guard to Magic Defense 219 and 244 (a2).
The Abode and the Holding are one layout, one way down: on foot a body reaches only the upper level's east half (item 4's
finding: the pit 0x...02A9, 10 m wide and 12 m deep, crossed only by a jump; retail's edge slide holds a walker at the
brink), so before the read the lead held the Holding's west half no-go (54 of 184 slots hunted; `TODO(m6-holding-pockets)`).

The agent size table (tokens of context at the end, calls): a1 Opus 330K 102; a2 Sonnet 170K 50; p1 Sonnet 301K 90; p2
Sonnet 293K 95; p3 Sonnet 248K 80; review Opus 242K 87; F1 Sonnet 187K 60; F3 Sonnet 173K 89; doc Haiku 199K 25. Over the
300K line: a1 and p1 (no cut mid-edit). No mod install.

The live window (the lead's backend, 02:28-04:06 UTC): the gate, round 1 (`cache/gate/m6-3-g`, 3,959 s, commit 1e7bf747):
`done ok=true`, every lane and solo step PASS: BSD Mage re-created `level=127`, the core loopbacks 19 passed 1 skipped,
`journey-mage` 12/12 `granted=0`, `autopilot-mage` `cycles=2 kills=63 deaths=1 trips=1 granted=0`, melee 9/9, archer 10/10
and its loopback, `test-tools` 8/0, the frames 3 of 3 clean (Enter-to-walk at most 47.5 ms), the leak scan clean. The
SELECTs: `use_portal_max_level_requirement` true; BSD Mage level 127. **The Holding's read** (D49; 03:35-04:05 UTC,
`cache/m6/3/live/holding-read.log`, headless `--scenario=fight --fight-ground=tusker-holding --fight-kills=0
--fight-minutes=30`, BSD Mage level 127 casting VII, on 54 of 184 slots): 150 kills in 1,800 s (300 an hour, burst 371),
348 casts (2.3 a kill), 12,003,323 XP (24.0 M an hour), 58 damage taken from 5 hits, 0 deaths, 0 mana wait, walking 342 s.
It is an upper bound for the band (a level-127 mage with VII against the plan's level-80 VI): the Holding is "the den with
bigger pay" on half its slots; the climber's own read is gate D's (item 11). The rates file's Holding row takes it as a
measured upper bound (the clerk, section 2.1).

G-A on m6/3 (`slice-check -Gate`, 04:10 UTC): build 0 warnings, 12,307 default (13 skipped: the named gap skips), 812 exhaustive; one rerun after the pending-alternate test was widened to any item (Hills Citadel names item 10). The baseline written 12,305 and 812 (a fresh worktree reads the NetFixtureTests pair 2 fewer). Spend by the meter: 24% at the start (00:30 UTC), 25% at the fields' merge, 28% at the review,
31% at the end (04:06 UTC); item 4's lead ran beside from about 01:00 with about ten slices, so the 7 points hold both
items; item 3's own share, by its agents' sizes, is about 3.5-4 points of its 4% (the +20% line not crossed, not separable
exactly). Flakes seen: `AutopilotAuditTests` "Collection was modified" in `WornMemory.Entries` once (F1, passed on rerun),
`PathPlannerTests.A_one_kilometre_plan...` once under load (F3); the recording tests fail while a headless run holds
`cache/sessions/*.lsrec` open (the doc pass, during the read): Timing candidates for item 6.

**Item 4, as run (2026-11-04 00:57 to about 07:00 UTC; the lead's notes `cache/m6/4/notes.md`).** What changed from
section 3's row: the lead ran in its own worktree `m6-4` beside item 3 (D47's order), cut from master b3ed89de (item 3's
fields); a read-only code map (Opus) and a world-facts check (Sonnet, the pinned world SQL parsed into
`cache/m6/4/world.sqlite`: 7 of 29 draft facts of LM5 and LM2 v3 wrong; LM10 never ran before the item ended) replaced
the survey. The slices: T1 the travel file (D50: `Session/Travel/travel-routes.json`, places, 28 portal edges, routes per
ground, ways home, every number with its SQL row and `TravelRoutesSqlTests`), T2 the hop leg, `RungRoute` and
`RungChangeStation`, T3a the gem, the hubs' ways home and the portals' facing, T3b the autopilot's travel rule, the way
home below 16 (D43), the tie memory and `RungChangeLiveTests`, T4a the learn trip and the buy-trip by the Town Network
(`TownNetworkTrip`, `lever-doors.json`: V at Dryreach, VI at Stonehold, Fort Tethana's gate is lever-only), T4b the
autopilot's buy-trip call (`m6-buy-trip-autopilot`) and the travel places; the walk slices W1 (a room goal past the loaded
tiles plans a horizon; rooms across two landblocks), W2 (NPC bodies on the plan), W3 (the island runs on the dats; a
flooded landblock is a wall, retail `CLandCell::find_env_collisions` 0x00533C60), W4 (floor crossings, the sill rule, room
detours: the Burrow 4 -> 196 cells, the Cave 3 -> 278), W5 (a tilted static stamped by its physics,
`BSPTREE::find_collisions` 0x0053B1A0; the sea wall in the tile builder), W6a (the building stamp asks the physics: Fort
Tethana's gate; the lane sill; `door-lever`: a door with Usable No is never Used, as in retail, though ACE would open it),
W6b (Holtburg's inner stair and Cindrue's; the Abode and the Holding are one-way-down dungeons whose far half needs a
jump: on foot 37 of 121 and 54 of 184 slots, `TODO(m6-abode-pits)`); item 3's walk gaps (the Cave's doorway, the
Burrow's lean) became W4 the hour they were found. One Opus review (1 blocker, 6 should-fix, 5 nits,
`cache/m6/4/review.md`: the journey's own trips and corpse run still recalled to a routed ground; the tie is one slot;
the way home from the body's ground) and the fix slices F1 and F2; one Haiku doc pass (docs/session.md sections 74-79
after item 3's 73, wayfinding.md, D50-D51, section 9's block); after item 3's merge (cac9eeee) master was merged in, and
the re-draft R1 (item 3's ten profiles on item 4's walk, lean 0.3, the Cave rung back to the Cave, `walk:new-colier`,
`m6-island-water-run` closed; agreed with item 3's lead) and R2 (the town scriveners' stops, the pit log, den-travel's one
tie slot, the loopback on the real profiles); the live fixes F3, F4, F5 below. D50 and D51 are the lead's; D52 the owner's
delegate's.

The agent size table (tokens of context at the end, calls): map Opus 255K 76; facts Sonnet 196K 45; T1 Sonnet 212K 46; W3
Sonnet 265K 87; W1 Opus 300K 103; T2 Opus 312K 89; W5 Opus 236K 70; W4 Opus 353K 121; W2 Opus 313K 121; T3a Sonnet 199K
53; T3b Opus 339K 121; T4b Sonnet 185K 50; W6a Opus 393K 159; W6b Opus 343K 108; T4a Opus 404K 114; review Opus 269K 73;
F2 Sonnet 231K 80; F1 Opus 345K 123; doc Haiku 267K 23; R2 Sonnet 153K 46; R1 Sonnet 246K 66; F3 Opus 339K 130; F4 Opus
223K 81; F5 Sonnet 122K 19. Over the 300K line: T2, W4, W2, T3b, W6a, W6b, T4a, F1, F3 (none cut mid-edit). Parallel
slices that edited one test file conflicted once (P1PlacesTests, R1 and R2); two slices' assumptions crossed once (T4a's
Fort Tethana test leaned on the gate stamp W6a opened: F2 re-aimed it at the lever rule).

G-A on m6/4 (86da7446, about 05:40 UTC, after master and every fix): build 0 warnings, 12,401 default, 936 exhaustive, 0
failed. The final G-A (0ca0b708, 07:5x UTC, after F6 and the doc passes): 12,407 default, 936 exhaustive, 0 failed; the baseline
written 12,405 and 936 (a fresh worktree reads the NetFixtureTests pair 2 fewer). No mod install. The live rounds (the lead's backend, the lock `cache/backend-owner.txt`, logs `cache/m6/4/live/`):
- Round 1 (04:26-04:29 UTC, `RungChangeLiveTests`, the Throwaway on `test-tools`): both cases failed at the first hop
  before a step: the fronts of Holtburg's Network portal were `goal-blocked`: it stands on a 0.26 m dais (static
  0x020019E3) the tile builder stamped as a wall, and no dat test had walked to any hop's front (the map proposed one,
  the brief left it out). F3: a static's flat top within the step-up is a step; an indoor front moved into its room; the
  body feed skips a creature whose Setup it cannot read (the "Bottle", weenie 40526, NpcLooksLikeObject);
  `TownNetworkWalkDatTests` walks to all 28 hops (48 of 60 walks pass; 12 pinned: `m6-facility-hub-rooms`,
  `m6-network-qalabar-step`, `m6-neydisa-network-front`). F4: the Facility Hub's way down is a 12 m ramp over floorless
  cells: the Refuge routes now come first for the island grounds and the Holding, the hub's second (M7).
- Round 2 (05:20-05:26 UTC, the same class): Holtburg's hop worked live (82.1 m to the front in 16.5 s, the seek, the
  Use, present in the hub); then the walk to the Refuge portal's facing front, which lies past the portal, touched it and
  the server teleported the body to the Refuge, which the leg read as a failed walk. F5: a teleport into the hop's
  destination during the walk is the hop taken (`taken=touch`), elsewhere a named failure; the approach side first when
  the facing front lies past the portal.
- Round 3 (05:41-06:36 UTC, `tools/live-gate.ps1`, `cache/gate/m6-4-g`, 3,285 s, the display woken and held): PASS
  test-melee (journey 9/9), test-archer (loopback 1/0, journey 10/10), test-tools (loopback 8/0), test (the re-create, the
  core loopbacks 19 passed 1 skipped), every solo step (the frame judges 3 of 3 clean, enter-to-walk at most 30.4 ms;
  live-phase-b; the Throwaway's frames; the leak scan, secrets 0); FAIL `journey-mage` (the den fight: 19 kills of 3 but
  the tour never reached the storey z -6 in 300 s, 16 walk cancellations by attackers; the plans equal master's, and item
  3's master gate passed the same struggle with 11) and `autopilot-mage` (the scripted death's respawn check read "no
  lifestone within 15 m" 5 ms after the arrival; item 3's master run logged the same re-measure reading "elsewhere"): both
  read as races, not item 4's code. The gate did not select `RungChangeLiveTests` (no item-4 area is in `-Loopback
  core`'s changed-path pick), so the rung change's live proof was not in round 3.
- Round 4 (06:40-07:09 UTC; approved by checkpoint 1's session under the owner's delegation: no code change, the two
  failed steps and `RungChangeLiveTests` by name; `cache/gate/m6-4-g-r4`): `journey-mage` done ok=true 12/12 (the den's
  lower floor reached) but failed the judge "spent_xp 0 under 1 (mage logistics station)"; `autopilot-mage` ok=yes
  stop=minutes but cycles=1 (judged at least 2), deaths=4; both are named in section 9 and placed in item 7 (they
  reproduce on master's code, D52's answer). `RungChangeLiveTests`, run beside the gate on `test-tools`: both hops worked
  live (Holtburg to the hub to the Refuge, 198 m walked); on the 609 m island run the Throwaway (about 15 health at level
  11, as the climber; never bound, unbuffed) was killed by island tuskers and respawned at its sanctuary, the Training
  Academy, which the leg read as `travel:run:moved`. F6: the loopback's mage bound and buffed first, a death on a leg
  named `died:<leg>:respawned=<cell>` (check, act, check), fight back on a run leg (M5 D88).
- Round 5 (07:30-07:37 UTC, the last, `RungChangeLiveTests` only): (a) failed in 13 s before any travel (the new supply
  grant throws `ground-plan-gap` for the Burrow: a rig gap, `TODO(m6-loopback-burrow-kit)`); (b) the bind and the buff,
  both hops live again (81 m, 115 m), then the 2.8 km run to the Holding: fight-back killed a White Phyntos Wasp, then a
  Tusker Slave (level 80) killed the level-61 mage: `fail=died:run:respawned=0xA9B40019` (named; the bind held). By the
  delegate's conditions no further fix: DoD 5's island leg live is `TODO(m6-island-run-live)`, placed in item 7's gate
  A with rounds 4 and 5's logs (`cache/m6/4/live/r4-*`, `r5-*`); the hops are proven live and every island run on the
  dats. DoD 5: the Town Network, the gates, the gem fallback, the station with check, act, check and `RungChangeTests`
  met; the island's surface runs met on the dats, live owed (gate A); the first-visit tie met in code (the Temples), live
  owed; the loopback written and run five times, its out leg not yet green.

Spend by the meter: 25% at the start (00:55 UTC, item 3 beside), 26% at 01:35, 28% at 02:05, 30% at 02:45, 32% at 04:30
and at 06:40 UTC, 33% at 07:29 UTC (the week resets 2026-11-09 10:00 UTC): items 3 and 4 together 7 points; item 4 about 4.5-5 points of
its 4% by its agents' sizes, past the +20% line by D52's answer (finish, at most 6%, at most three live rounds). Flakes
seen: `QualitiesWeenieRecordingTests` and `RecordedDescriptionTests` while another process held a session recording open,
`PathPlannerTests.A_one_kilometre_plan...` once under load: Timing candidates for item 6.
**Item 5, as run (2026-11-04 13:08 to about 18:00 UTC; the lead's notes `cache/m6/5/notes.md`).** What changed from
section 3's row: the lead ran in its own worktree `m6-5` (branch m6/5 cut from master 239847d8); a facts slice (Sonnet,
29 draft facts of LM1 v2 and LM5 checked against the world SQL and ACE, 2 wrong) and a read-only code map (Opus) ran in
parallel first, and the contract between the parallel slices was fixed in the notes before they started. The slices:
Q1 the step vocabulary, `QuestReads` (ACE's exact XP and kill-task lines, Player_Xp.cs:114, QuestManager.cs:619-626) and
`QuestConfirmRule`, the headless Yes/No; Q2 the timers per character (`JourneyContext.CompleteQuest`, the checkpoint
store); Q3 the shared `QuestStepLeg` (extracted from the Pathwarden's runner, D56), `QuestStation` and the kill step; Q4
the fight's `want=`, `until=item:`/`until=chat:` and the pickup's refusal; Q6b the Cave of Alabree profile (D54) and
Shoushi and Lin in the travel file; Q6a the quest files (the Blood Shreth and Tusker Guard kill tasks, nine
`tusk-<kind>` files, D57); Q5 the autopilot's tusk errand (`AutopilotQuestRule`, `turn_ins=`, D58) and
`TrophyLiveTests`; W and W2 the indoor goals (the cave-mouth doorway lean 0.3 for buildings, a hole over a ramp is a
stair; the Alabree ramp's two physics causes kept as a WIP patch, `cache/m6/5/w2-ramp-wip.patch`); one Opus review (3
blockers, 6 should-fix, 5 nits, `cache/m6/5/review.md`) and F1; F2 (`steps=<from>-<to>`, the loopbacks reshaped by
D62); a Haiku doc pass (docs/session.md sections 80-83, D53-D62, section 9's block); the live fixes F3 and F4 below.
The three indoor goals the walks needed (the Alabree entry, Brighteyes's hut, Shoichi's door) were found by the dat
tests, not live; they are pre-existing wayfinder gaps and are placed (D62). D53 and D61 are the coordinator's under the
owner's delegation; D54-D60 and D62 the lead's.

The agent size table (tokens of context at the end, calls): F Sonnet 264K 76; M Opus 341K 111; Q2 Sonnet 128K 27; Q1
Opus 240K 76; Q3 Opus 377K 103; Q6b Sonnet 307K 95; review Opus 289K 89; W and W2 Opus 440K 163 in all. Q4 (Sonnet),
Q6a (Sonnet), Q5 (Opus), F1 (Sonnet), F2 (Sonnet) and the doc pass (Haiku) ran to their ends; their sizes were not
recorded. F3 and F4 were the lead's own. Over the 300K line: Q3, Q6b, M, W/W2 (none cut mid-edit). No parallel slices
conflicted.

G-A on m6/5 (04b93b1c, about 15:10 UTC, after F2 and the doc pass): build 0 warnings, 12,564 default, 967 exhaustive, 0
failed. The item-end check (`slice-check -Changed -AllSizes`, d7f4727d plus the record, about 17:39 UTC): build 0 warnings, 12,568
default passed, 0 failed; retail-ui, the offline player and its checks, play-checks (800x600 220/0), record-audio and the
shell frames PASS (1920x1080 one frame-time row, report-only); the baseline written 12,566 and 967. No mod install. The live rounds (the lead's backend, the lock `cache/backend-owner.txt`, logs
`cache/m6/5/live/`, D61: at most three, round 1 joined with the gate):
- Round 1 (15:14-16:40 UTC, `tools/live-gate.ps1 -KeepBackend`, `cache/gate/m6-5-g`, 3,934 s, the display woken and
  held; then the solo-lane classes by name on the kept backend): PASS test-melee (journey 9/9), test-archer (loopback
  1/0, journey 10/10), test-tools (loopback 8/0), solo (11 steps: the three-run rules, the frames, the leak scan), test
  (re-create, loopback 19/0/1 skipped, autopilot-mage ok=yes cycles=2 kills=70 deaths=2 trips=1, report-only
  interrupted=2 of 1). FAIL test journey-mage 11/12: den-fight's storeys 1 of 2 at 300 s with 18 kills of 3: eleven
  walks to the lower floor (0x01050263) planned Found and each cut by an attacker's self-defence (M5 D88): the known
  `m6-gate-den-storey-race` (item 7; item 4's round 3 had 16 cuts), not item 5's change (D61 condition 3), recorded.
  `AcademyChestLiveTests` (test) PASS in 77 s. `KillTaskLiveTests` and both `TrophyLiveTests` cases failed in 13-16 s
  at the build: `KitPlan.For` threw `ground-plan-gap` for a ground with no vendor kit (the Cave, the Burrow): item 4's
  `m6-loopback-burrow-kit`, copied into item 5's loopbacks. F3 (f45e14d1): `stockOnly` on `GearKit.Build` and
  `KitPlan.For` (the foci and the stock, not the den's keeper heal), passed by the three Throwaway loopbacks
  (`RungChangeLiveTests` too); every play caller unchanged and still failing by name.
- Round 2 (16:28-17:01 UTC, the three Throwaway cases by name): all three failed on item 5's rig: the kill task's
  build-time Primary Portal Tie fizzled four times at level 10 (the tie is not needed: D60's way home is the recall);
  the Burrow hunt's bind tie and buff were refused the magic mode (the stock-only kit had no wielded caster; ACE
  Player_Combat.cs 872-880); the Brighteyes case's grant wrapper waited 1,800 s for a world it never logged into. F4
  (d7f4727d): the stock-only plan carries the den's vendor Wand (the climber buys its Wand by level 10, item 2) and makes
  no build-time tie (`KitPlan.StockOnly`); the wrapper logs in before the grant.
- Round 3 (17:05-17:13 UTC, the last, the same three cases): the builds passed (the Wand granted, the tie skipped);
  each journey then failed at its first station, the bind's tie: "no caster held", the Wand in the pack and not
  wielded. The gate's journeys wield it at their gear station first; the loopbacks start at the bind, and the gear
  station builds the full kit, which a kit-less ground refuses. By D61 no fourth round: the live proofs of DoD 7 and 8
  are `TODO(m6-quest-loopbacks-wield)` (wield the pack's caster before the bind's tie, as `PortalTieLeg` does, then the
  three cases), placed in item 7 beside `m6-brighteyes-walk`, since gate A's one tusk runs the same path.

DoD 7 (the quest profile): `Quest` whole and the six step kinds, the reply and reward lines read, the timers per
character, the headless Yes/No, the station and `steps=`: met in code and the rig (`QuestProfileTests`,
`QuestStationTests`, `QuestConfirmRuleTests`, `QuestTimersStoreTests`). DoD 8 (the kill task and the tusks): the
kill-task and trophy shapes, the nine tusk files, the autopilot's errand and the kill tasks at the rungs met in code and
the rig (`KillTaskTests`, `TrophyQuestTests`) and the builds proven live; the live proofs (one kill task armed, killed and collected; one tusk taken and
turned in) are owed to item 7 (`m6-quest-loopbacks-wield`, round 3). The Eater Jaws, the Lost Pet and the Faces of the Mukkir
(Expert), and "one of the four others on a built character", moved to item 9 (5-R9).

Spend by the meter: 34% at the start (13:08 UTC), 35% at 13:23 and 13:41, 36% at 14:09, 37% at 14:31, 38% at 14:58 (the
+20% line passed: D61, finish at most 6.5%), 38% at 16:20, 39% at 17:01 and 17:15 UTC (the week resets 2026-11-09 10:00 UTC):
item 5 about 5-5.5 points of its 4.5%, inside D61's cap. Flakes seen: `m6-gate-den-storey-race` (round 1, item 7). A
lesson: the item-end check started beside round 2 failed its build (MSB3027: the loopback's test host held the
worktree's DLLs); never build an item worktree while its loopbacks run.

**Item 6, as run (2026-11-04 18:04 to about 23:45 UTC; the lead's notes `cache/m6/6/notes.md`).** What changed from
section 3's row: the lead ran in its own worktree `m6-6` (branch m6/6 cut from master d83d013e) under D63 (checkpoint 2's
answer: item 6 now, item 7 this week, the weekly stop line about 90%, no D3 cut). Phase 1 ran three read-only agents in
parallel: a facts slice (Sonnet: LM11 against LM12, LM13 checked, ACE read; `cache/m6/6/facts.md`; LM11 0 wrong, LM12 1
partly wrong, LM13 0 wrong) and two code maps (Opus: `map-death.md` and `map-menu.md`, LM15 checked in the code: 26 of 53
rows needed a correction). The contract between the parallel slices (the failure tokens, the line fields, the seams) was
fixed in the notes first. The death half's slices: C1 (the 0x04A3 rung-change path asked again), D (the journey's death
station after a death in any station), E, F1 (the vitae ledger), A, B1 and B2 (the walk seam: one named refusal per walk,
the kept walk), I, H (`LowRungDeathLiveTests`, the Throwaway at levels 6 and 12), C2 (`route=leg` and `StopAtPlace`, one
named route retry), F2 (the retreat: `RetreatRule`, `retreats=`, one `WornMemory` per run), F3 (the resume's loot queue).
The menu half's: MA, MB (the run-time task `AutopilotTask`: job | quest:<key> | errand), MC (the contracts moved to
`Session.Contracts`), MD1 (`/auto <task>`), MD2 (the `AutomationMenu` window, a placeholder, and the "Jobs" button in the
tools panel; frame 11), ME, MF (the kit re-read closed as designed), MG (the account formula for a climber with no focus),
MH (the orphaned-login probe). Live round 1's fixes: R1F (the bind skips Lifestone Tie without Lifestone Recall,
`tied=skipped`; `WarBoltPick.ChooseCastable`; `MagicBeforeCast`) and R1G (the death handler's top-up heal dropped on no
components). One Opus review in two halves (`review-death.md`: 1 blocker, 8 should-fix, 6 nits; `review-menu.md`: 1
blocker, 8 should-fix, 7 nits) and its fixes FXM1 (the task's fight-back capped at 45 s with a 5 s lull), FXM2, FXD1 (the
heal casts the highest Heal Self the book knows and drops a refused one), FXD2, FXD3 and FXU (the menu's row click, the xp
column, the reconnect check's ERROR lines). A Haiku doc pass (docs/session.md sections 84-89, D64-D69, section 9's
block). D63 is the coordinator's under the owner's delegation; D64-D69 are the lead's.

The agent size table: about 30 agents (phase 1: one Sonnet, two Opus; 23 slices, Opus for the design-heavy ones (C1, D,
H, MB, MD2, R1F, the review), Sonnet for the rest; the doc pass Haiku; six fix slices). Per-agent sizes were not
recorded this item (a lesson for item 7). No parallel slices conflicted; one contract move (MC) was accepted at its merge.

G-A on m6/6 (564f6261, about 21:00 UTC, after the review fixes): build 0 warnings, 12,820 default, 967 exhaustive, ok=true.
The item-end check (`slice-check -Changed -AllSizes`, e47fc801, 23:14-23:43 UTC): build 0 warnings, 12,825 default passed, 967 exhaustive, 0 failed; retail-ui, the offline player and its checks, record-audio, the shell frames (11 at each size), golden viewpoints and the fly path PASS; play-checks 235/0 at 800x600 and 1280x720, 234/1 at 1920x1080 (one frame-time row, report-only above 800x600); ok=true; the baseline written 12,823 and 967 (four tests
moved to the Timing tier by name, a named lowering). No mod install. The live rounds (the lead's backend, the lock
`cache/backend-owner.txt`, logs `cache/m6/6/live/`, at most three):
- Round 1 (18:45-18:56 UTC, `LowRungDeathLiveTests` from a snapshot worktree at 373cff80): (b) the Burrow at level 12
  PASS (report-only), (a) the outskirts at level 6 FAIL at the build. Found live: the kit asked for the Copper Scarab of a
  Lifestone Recall the Throwaway lacks (a test fix); the bind's Lifestone Tie fizzled four times at level 13 though it
  serves only the recall (R1F, `tied=skipped`); the run leg's fight-back cast Flame Bolt IV with no components (0x0400)
  and the death followed on the island run (R1F); the journey's death station followed (D, proven live); the death
  route broke on one server correction in the hub (C2's route retry); the death handler's top-up heal cast about 2,250
  times into a 0x0400 refusal (R1G, then FXD1 for any permanent refusal).
- Round 2 (21:05-23:12 UTC, `tools/live-gate.ps1 -Tag m6-6-g -KeepBackend` at 564f6261, `cache/gate/m6-6-g`, 4,010 s,
  the display woken and held): **done ok=true**. journey-mage 12/12 (the death station: `corpse_recovered=yes
  route=recall items_back=7`), journey-melee 9/9, journey-archer 10/10, autopilot-mage ok=yes cycles=2 kills=74 deaths=2
  trips=1 granted=0, the loopbacks 19/0/1 skipped (test), 1/0 (test-archer), 8/0 (test-tools), the frame judges 3 of 3
  each, the leak scan clean, godot_errors=0 everywhere. Two findings: (R2-1) the autopilot's `interrupted=2(=1:NO)`
  (report-only since item 4's gate) was a double count: the hand-back's store reads empty once, but item 4's tie memory
  read used that read up, so the checkpoint written at the /stop was added on top of the carry (deaths and kills
  doubled too). The lead's fix: `ColdReadOnceStore` in Client with `ReadForTies` for the tie memory, two tests. (R2-2)
  `LowRungDeathLiveTests` by name on the kept backend failed in its build in 13-16 s: round 1's test fix had filtered
  the spell table the kit reads. The lead's fix: `KitPlan.For(..., withheld:)` (a withheld spell burns nothing; 2644
  burns the same scarab and the bind skips it), a GearKit test (e47fc801). Rerun on the same backend (22:14-23:11,
  `live/r2b-lowrung.log`, `r2c-lowrung-a.log`): (b) PASSED (report-only, 18 min): the bind `tied=skipped`; the buff
  20/24 (the Throwaway has no Item Enchantment); the rung change failed at the run to the Burrow's entry (the retreat
  fired at health 11/28 under the derived 50% with a Male Tusker attacking, then the death on the island run: item 7's
  `m6-island-run-live`); **the inserted death station ok=true with `route=leg corpse_recovered=yes items_back=1`,
  vitae 5%, `gear_restored=yes`: the island corpse run proven live**. Its `route=rung-change` expectation was stale
  (D67's `route=leg`) and is widened. (a) FAILED at its buff station after 900 s (0 of 24): the Throwaway learns the den
  mage's whole book (24 lines) at level 6, which 125 mana cannot carry, while the climber at 6 knows only what its plan
  bought (item 0's climb: `buffs=1/1`); and its Stamina to Mana I nets less mana than it costs (10 for about 9). Named,
  placed item 7: `m6-lowrung-loopback-book` (the build teaches the plan's book at the level) and
  `m6-mana-dance-net-yield` (judge the transfer's yield before the press). The first rerun's (a) was cut by the lead's
  own shell limit (30 min for both cases; no process left). Backend stopped and the lock removed at 23:12.

DoD 13 (death on the ladder): the vitae ledger, the drop rule (`corpse_recovered=none-needed`), the corpse run by the
travel file (`route=rung-change`, `route=leg`), the retreat rule for grounds other than the den and the climb resumed
are met in code and the rig (`DeathHandlerTests` with the drop rule, `RetreatRuleTests`, `AutopilotRetreatTests`,
`VitaeLedgerTests`); live, the scripted mage death in the gate (`corpse_recovered=yes route=recall items_back=7`) and a real
death at level 13 on the island run recovered by `route=leg` (round 2, case (b)). The loopback's outskirts case (a)
(a scripted death at level 6, `none-needed`, the climb resumed) is owed to item 7 (`m6-lowrung-loopback-book`). DoD 14
(the menu): the job list on screen (the "Jobs" button, F7; frame 11) and in the inspector, `level up` (the ladder and
the trophy errand; its round half item 9's, D65), `do a quest` (the catalog by level with the open timers and the xp),
`/stop` and `/auto <task>`, the hand-back resuming (its count fixed in round 2): met in code, the rig and the
play-checks (235/0), the frame checked by the lead.

Spend by the meter: 40% at the start (18:04 UTC), 41% at 18:20, 44% at 19:06, 46% at 20:30, 47% at 22:13, 47% at 23:45 (the
week resets 2026-11-09 10:00 UTC): item 6 about 7-8 points of its 4.5% share (+20% = 5.4%), an overrun reported, not a
stop (D63); the week's projection stays far under 90%. Flakes seen: two frame-time rows under contention (reported); the
`WornMemory.Shared` race (fixed by F2: one memory per run). Lessons: record each agent's size at its merge; a test fix to
a loopback's build must itself be built and run offline before the round (round 2's loopback failed at a filter the
offline tests never ran).

**Item 7, as run (2026-11-05 01:26 UTC to 2026-11-07; the lead's notes `cache/m6/7/notes.md`).** What changed from
section 3's row: gate A was one fresh climb in a night; it became 22 stretches of one climb over two days, with the
item's fixes merged between stretches, and the item cost about ten times its share. The lead ran in its own worktree
`m6-7` (branch m6/7 cut from master 7206b1be). Slices A to Z and AA to BF ran one at a time or in pairs; the live runs
came from the snapshot worktree `m6-7-live`, refreshed at each restart. The server's landblock unload race was found
live and closed by a guard in the mod (slice AJ, D-rows of section 7), so the mod was reinstalled once, by the lead,
under the `-ModOnly` rule (DLL fe302220).

**The fixes by theme.** Quest and rig (A to P: the side stairs of the lanes and Brighteyes's walk, the storey race, the
scrivener stops, the run share, the loopbacks' wield, the facility hub rooms, the run leg's touch, the fallback route);
health and the survival line (R, U, X, AA: the experience spend's health rule from real hit sizes, the owner's
correction of 2026-11-05); money and the kit (V, AK, AT, AU, AX, D105: the bootstrap order, the 75% bar for buffs, the
sale trip and batches, the foci, the notes); the ladder's order (AW: one owner of the rung, `RungOwner`, after the
Lodge's gate was passed three times by three paths; the Burrow restored, AR); mana and rest (AB, AD, AN, AZ, BE: the
pull rest, the dance, the full bars, lying down, the pass that ends when attacked, the reserve, the way out); death
(AE, AG, AH, AY, BB, BD: the rewear, the corpse replacement, the corpse gate, the big pack hold, no keeper under
attack); walking (Q, Z, AI, AJ, AM: every dungeon's static collision, the via points over the island, the keep-off of
3.14 m around portals, the wall stay). A level-up rule that silently did nothing was the commonest fault found; the
owner's rule of 2026-11-06 made every rule answer for what she really had (`cache/m6/7/rule-audit.md`).

The agent size table: 56 agents (29 Opus, 26 Sonnet, 1 Haiku), about 11.9 M output tokens in all; peak context 300 K at
the median, 502 K at the largest (R), and the largest ten, all Opus, between 400 K and 502 K: the design-heavy slices of
the climb (R, AR, AN, AJ, AK, AX, X, AI, BD, U). About a dozen Opus slices overran the 300 K budget by a third or more; none
stopped mid-edit. Slice AV looped on its hand-back and was stopped by the lead.

**Gate m6-7-g** on 3898cc6a (2026-11-05 12:40-13:46 UTC, 3,965 s): every lane PASS but journey-archer
(`precondition:hostile-in-reach`, a Banderling Bandit at 1.1 m). Steps round 2 (ef5c606a, 13:47-14:00): mage 12/12,
archer 10/10. Steps round m6-7-g3 (`autopilot-mage`, 107992e8, 2026-11-07 05:54-06:25): `ok=yes cycles=2 kills=94
xp=2777336 deaths=1 trips=1 granted=0 retreats=0`, the staged death live: `replace=robe+gauntlets` bought for 1,553
pyreals, worn, `rewear=none`, `rearm=pack`, corpse recovered 7 of 8 with the replaced gauntlets left on it by name.
The item-end check (`slice-check -Changed -AllSizes`, d346ca1b, 2026-11-07 04:42-05:16 UTC): 13,973 default passed, 0
failed, 4 skipped, and every engine, retail-ui, offline-player, play-checks (237 at each size), record-audio, shell-frame
(11 at each size), golden and fly-path step PASS, `ok=true`. Rerun on the final tip (25810a81, 2026-11-07 06:29-07:03 UTC):
14,026 default passed, 0 failed, 4 skipped, `ok=true`.

**Gate A, the climb.** A fresh `Winnie` from level 1 with `granted=0` throughout. Level 15 at 2026-11-06 12:12 UTC, 22.2
hours on the frozen tree: about 14 kills an hour against the floor of 30, because the outskirts' target list missed
Gnawer Shreth and the wider spawners (D85); list fixed, the first hour after it read 63 kills an hour. Level 20 at
23:53 UTC, 11.2 more hours of restarts and fixes. Level 21 about 2026-11-07 01:50, level 22 about 03:34. The Female Tusk,
gate A's tusk (D100): taken 03:05 UTC from the Burrow by the pull, turned in 04:28 UTC: `done=yes xp=+100000
reward_line=100000 timer=saved`, the title, the Aphus Lassel gem (D107). Rung changes: the outskirts, the Burrow, the Lodge by
the hub, each by the ladder. So the gate's measured fields are met: level 20, `granted=0`, the rung changes the ladder
asks, one tusk. **"In one night" and "unattended" are not met**: 33 hours to level 20, with 21 restarts. Rates: the
outskirts 63-110 kills an hour; the Lodge 100-120 at its best, 24-37 under the pack hold's first three slots. Eleven
deaths, none on the outskirts: 12:24, 12:56 and 13:27 (the Lodge before the kit), 21:17, 23:27, 23:58, 01:17, 01:56, 03:37,
05:01 and 05:53 UTC (mana, the refresh in a lull and the trips and keeper under attack; D108, D109). The last two
were dry-mana deaths the way-out rule answers (BE, D110). The rule's live proof, stretch 22, 2026-11-07 06:58 UTC: with the
hold cleared she made 11 kills in 7.5 minutes, then at mana 76 of 201 with a tusker on her left by Lifestone Recall, home
in 11 seconds, full pass, and back in by the hub at 07:09: 11 minutes out, no death, `retreats=1`, the run going on. That
round is about 35 kills an hour against the Lodge's floor of 75: the price of leaving, reported, not hidden. Frames of the Lodge fight were taken from the live window
(`cache/m6/7/frames`, not tracked): robe, hood and tuskers right; the spell window hides her hands, so the held caster is
read from the paper doll and `gear=wielded`, not from the figure.

Stretches: 1 frozen tree to 15; 2 the Lodge twice, the owner closed the client on the unload race; 3 holding outside to
16; 4-9 the kit and the first full pass; 10-12 Recall and the home routes; 13 the Lodge with the kit; 14-16 the first
long fights, to level 20; 17-20 the tusk's pull, the trips; 21 the turn-in; 22 the way out.

Mod installs: one, the unload guard, `-ModOnly` from the item worktree, `LIFESTONE_ACE_UNLOAD_RACE=ace` restores retail's
race. Spend by the meter: 47% at the start (2026-11-05 01:30 UTC), 50% at 03:26, 73% at 2026-11-06 23:50, 78% at
2026-11-07 06:27 (the week resets 2026-11-09 10:00 UTC): item 7 about 31 points of its 3%, an overrun reported to the
coordinator along the way, kept going by the owner's direction and D63's line of 90%. Flakes seen: the frame window under
contention in the three-Godot lanes, reported only. Lessons: a stop must alarm by the process ending, not a log line; a
watcher's filter must flush each line; a run on a frozen tree hides its own list mistake for a day, so the floor needs its
alarm from the first hour; a fix merged while the climb runs proves nothing until a restart reads it live.

**Item 7's finish, as run (2026-11-08 16:26 UTC to 2026-11-09; the lead's worktree `m6-7-finish`, branch m6/7-finish, cut from master 9fa8352a).** The owner's three asks: the coin change, item 7's rows, a quick 1-20 sprint. Steps 1 and 2 merged first as 9409b17a (D111, D112, section 9's block "Item 7's finish"); the owner's cap (D112) came in by message during step 2 and was built before the sprint, so the sprint tests it from level 1.

**The sprint** (`cache/m6/7/live/finish-sprint`, not tracked; a fresh `Winnie`, `granted=0`, no fixes and no restarts by hand). 2026-11-08 18:00 to 2026-11-09 06:15 UTC, 736 minutes. **Gate A's bar is not met: level 19, not 20.** Level 6 at 18:05, 10 at 19:10, 15 at 22:19, 16 at 23:31, 17 at 01:26, 18 at 02:51, 19 at 04:27. The rung changes the ladder asks ran (outskirts, Burrow, Lodge). The Female Tusk was turned in live at 01:28 UTC (`quest: key=tusk-female done=yes xp=+104110 timer=saved`), so gate A's tusk is met again. Restarts 0, against gate A's 21; deaths 1, against 11: 2026-11-09 01:48 UTC, a Jungle Reaver on the road at 0xF9800019 during a supply trip, 20 hits for 94 damage at 65 maximum health. Verdict line: `level_start=6 level_end=19 kills=42 deaths=0 granted=0 armor_buffs=4:4:4:4 damage_factor=0.089 casters=2 rung_changes=15` (its `kills` and `deaths` are the last stretch's, not the night's).

**How it ended.** The launcher's hard timeout killed the client at 735 minutes (exit 124) in the middle of a walk. The 720-minute stop never fired: the rule reads only between cycles, and she had begun another cycle and a trip. Named `m6-minutes-stop-safe-point`.

**Rates.** Outskirts 71 kills an hour (441 in 6.2 hours; level 6 to 16); Burrow 35 (42 in 72 minutes; its floor 7); Lodge 17 (78 kills in 4.5 hours, its floor 75; gate A's best 100 to 120). The Lodge's figure leaves out kills on trips. Spend of the night's raises: Creature 15.2%, Max Mana 11.3, Item 10.4, Focus 10.1, War 9.9, Life 9.9, Self 9.5, Strength 7.4, Endurance 7.0, Max Health 4.9 (gate A's Strength 26.6 and health 18.7).

**Why the Lodge was slow: the lead's own change.** The Lodge's Mana Potion was set to trip at 1 in step 2, on the reading that potions were rarely drunk. She emptied them, and the counters sent her home nine times: 01:40, 02:41, 03:05, 03:21, 04:14, 04:50, 05:14, 05:38 and 06:12 UTC. The eight finished trips cost 119 minutes of the Lodge's 4.5 hours, and the 01:40 trip is the one the night's only death came on. All trips together: 195 minutes (learn 30, foci 12, potions 119, components and the rest 34). The change is undone (`trip_under` 0 again). Whether she would have reached level 20 without it cannot be proved; 19 to 20 was the one step left.

**What the night measured.** The pack-count line, fights by their peak of awake creatures within 24 m: 1 in 46 fights, 2 in 8, 3 in 13, 5 in 2, 6 in 3, and one each at 7, 8 and 9. The way out left a fight by recall for mana 10 times, with no death in the Lodge. Coin: the one real death left 7,286 pyreals on a corpse, and she left it (`leave-corpse:cell-unsafe`, a road cell on no ground's list); the safe-spot rule answered as built and no coin walk happened. Buffs skipped for want of components: 225 misses, led by level III of Life Magic Mastery 27, Strength 26, Invulnerability 22, and 18 each of Willpower, Quickness, Endurance and Coordination: the component rule (D115) answers these.

**Second sprint.** Recommended, because the miss came from a defect the lead added; the owner's call. The rules built after this sprint (D114, D115) and the undone trip have not been read live.

After the sprint, the rules D114 and D115 were built and the potion trip undone (3e5a6e75, `ManaOrder.PressLevelOf`, `ResupplyStation.ScrollKit.cs`); neither has run live. Final check on 3e5a6e75 (`slice-check -Changed`, 2026-11-09): build 0 warnings, 14,065 default passed, 0 failed, 6 skipped, every step PASS, `ok=true`; the baseline is now 14,065. The load-sensitive timing test `A_one_kilometre_plan_takes_low_single_digit_milliseconds` failed in plain `dotnet test` runs of the whole solution and passed alone; the slice check leaves that tier out. Spend by the meter: 82% at the finish's start, 90% (the stop line) at 2026-11-09 06:20 UTC, about 8 points; the build after the reset is not in that figure.

Mod installs: one, the coin rule, `-ModOnly` from the worktree (DLL b93f9853). Lessons: a change to a ground's trip line needs the rate of the thing it counts, read from the logs, before it ships; a monitor's filter chain must flush every stage (a `cut` swallowed the first rehearsal's lines); a level read from a cycle's end line is not a stall alarm when one fight runs for an hour.

**Items 8 and 14 and the player rules, as run to the merge (2026-11-09 to 2026-11-13 04:00 UTC; the notes `cache/m6/8/notes.md` and, from 2026-11-10 23:37 UTC when one agent took the coordinator's, item 8's lead's and the harness's seats, `cache/m6/takeover/notes.md`).** Merged to master on the owner's word before the items' gates (D134); what each still owes is in section 9.

- **Item 8** (branch m6/8): the six quests of D118 built into the climb (the Atlan Wand chain, the Minor Smoldering Stone, four fetches), the survival layer (D119-D123: one layer above every activity; the last resort for a failed way home; sell first, then buy), the fight's mana loop by the sum (M6 8 H). The long rounds on Qwinnie from 2026-11-09 (long3 to long7c) found the faults the reroll was made for: six deaths of a level-27 climber on 2026-11-11, one disease (no mana, no heal, no recall). Not seen live yet: the wand's chain, the stone, the fetches' rooms (the quests ran off, `-NoQuests`, during the sprint).
- **Item 14** (branch m6/14): the buff bot in the server mod (S0-S2), the bot's build order (S3: Item Enchantment, Mana Conversion, Creature Enchantment), health drinks and tinctures, the leather set, the bot's word `all` (28 lines, 2026-11-12), the eight armour banes, Gold and Pyreal Scarabs as town stock at Uziz, the purse (the Jeweler; the learn trip counts the trade notes), the den run and its rehearsal (parked, D130), then on 2026-11-13 the Abode from 40 (D128), the live bolt cap (D129), the Abode's kit to the Cave's standard (its `fight` block, potions, tinctures, scarabs, level VI components), and the walk round an object that only ignores collisions (the Uziz town marker, wcid 49606: three trips stood still at the Town Network's drop on 2026-11-13 03:44-03:53 UTC; fixed in `RoutePlay.StopsTheBody`, the physics' own rule). Not done: S4 (the bot's look, D126), S5 (the climbs with the bot on and off).
- **The player rules** (branch m6/15, the owner's rule of 2026-11-11): the autopilot casts only from the spell bar and drinks only from the hotbar.
- **The climb (the sprint, reroll 3):** a fresh Qwinnie from 2026-11-12 00:42 UTC; level 40 at 2026-11-13 01:00:56 UTC, two deaths (the Cave at 28, the Temple's road at 32). The Cave from level 22: 1.16 to 1.44 M XP an hour, 222 to 277 kills an hour. The Abode's first 21 minutes at level 40 (2026-11-13 04:09-04:30 UTC, Flame Bolt V): 58 kills, about 2.9 M XP an hour, hits on her 1 to 4 (the largest 10), health never under 104 of 156.
- **Spend:** the week of 2026-11-09 read 50% at 2026-11-13 04:40 UTC (the stop line 90%, reset 2026-11-16 10:00 UTC).

### As run after 2026-11-13 (F-0911)

One line per merge to master from 2026-11-13 to 2026-12-09, oldest first, from `git log --first-parent master --merges
--since=2026-11-13` (the subject, shortened). Where the work sits:

- **Item 14 (the buff bot; S4 and S5 with the hub walk, the quest kill and the plan's walks):** its branch merged inside
  `m6/long-run` (2026-11-18, `929199707`, 719 commits; the `M6 14` commits are in that range).
- **Item 16 (the one engine):** the same merge (the queue E0 to Q13), then the fixes through 2026-11-27 (`m6/fight-walks`,
  `m6/pilot-*`, `m6/no-give-up`).
- **Item 17 (the real buff bot and its bank):** the `m6/real-bot` merges of 2026-11-22.
- **Sprints:** the `sprintNN-fixes`, `wave*`, `audit-fixes`, `fresh-fixes` and `walk-sprint20` merges (2026-11-19 to 2026-11-25).
- **Mod installs:** none is a merge; they are `setup-server.ps1 -ModOnly` runs by the lead, recorded in `docs/session-log.md`
  by section. A merge that changes `server/` is listed below under its own subject.
- **The finalization:** the `m6/fin-*` merges of 2026-12-08 and 2026-12-09, in the batches the subjects name.

- 2026-11-18 `929199707` m6/long-run into master: M6 item 16 the one engine (the queue E0 to Q13), the Atlan wand's chain, the command system, Koji's bot dance, the hub walk and the portal hand-over, climb.ps1 -Record; no quoted spe...
- 2026-11-18 `1a3e8c14c` m6/redoubt: the rung of levels 5 to 9 hunts the Holtburg Redoubt (M6 D140)
- 2026-11-19 `4cc7fe3b2` m6/audit-fixes into master: the leveling audit's fixes
- 2026-11-19 `6dfdb30b2` m6/audit-fixes into master: tusks timed from the pickup, sought at their carriers, turned in only on trips home
- 2026-11-19 `cd9525d94` m6/audit-fixes into master: run 5's four faults (stuck walks, a person on the route, components, a second tusk)
- 2026-11-19 `34f83fc6f` m6/audit-fixes into master: a looted scroll she does not know is kept and read on the spot
- 2026-11-19 `e9b0dca68` m6/audit-fixes into master: no non-retail server errors, busy reads at the server's time, learned spells on the bar, the Academy Wand, ladder errands at the cycle's check
- 2026-11-19 `4dd6b22a5` m6/onscreen-start into master: the climber's re-creation through the screens, her start-up with the bot first, and the climb in one recorded window
- 2026-11-19 `982623c71` m6/audit-fixes into master: the fight's magic stance after a scroll read and on a stance refusal
- 2026-11-19 `96582f24b` m6/sim-heals into master: the fight simulator plays her own in-fight rules (heals, drains, Stamina to Mana, the kill order), --with for life spells and --bars for a climber's vitals
- 2026-11-19 `5b5575fba` m6/retreat into master: the Tusker Retreat is the 10-14 rung's ground, the Burrow its alternate
- 2026-11-19 `161b6f3ae` m6/heal-spend into master: the fight's fills cast only when they pay (expected give and cost, the incoming priced, a health top-up waits for the next kill)
- 2026-11-19 `69ebd6fdf` docs/friendly-readme into master: a short, friendly README; the technical content in TECHNICAL.md
- 2026-11-20 `4aba3671f` m6/delete-pace into master: the on-screen delete held for the video; the stance check line says what its number measures
- 2026-11-20 `4d0e88adb` m6/wear-score-impen into master: armour is scored on a piece's own numbers (the enchantments on it are taken out of its appraisal before her lines are added)
- 2026-11-20 `511eb3f84` m6/trip-fixes into master: lifestones on the walk plan, the Foci of Artifice seller's stop, no weakening scrolls, component lines that outlast a burn, the hourly rule's reason when a trip goes
- 2026-11-20 `3db0db30d` m6/drop-unsellable into master: the sale drops at the home what ACE marks unsellable and no rule keeps, on the first refusal
- 2026-11-20 `00bc1c5ee` m6/holding-at-60 into master: the Tusker's Friend plates' walls take the box ACE fires on, and the ladder sends the climber into the Tusker Holding at 60
- 2026-11-20 `5509bb0a4` m6/approach-report into master: --autopilot-rung-holds=report (climb.ps1 -RungHoldsReport): only her level holds a rung
- 2026-11-20 `5ce04d3bd` m6/cantrips-first into master: great cantrips first, in the owner's order; an item's built-in spells that are no cantrip are ignored
- 2026-11-21 `daec61e38` m6/undrainable-fills into master: the fight's drains priced at the source's drain resistance, and no stamina drain at a kind that lets none through (the Armory's 9-group: dies 70% -> 0.2%)
- 2026-11-21 `70f9a55a5` m6/safe-load into master: up to 150% in a known dungeon on the level-up job (held to what her jump clears), no trip to sell before 40 minutes, full-pack trips only for great cantrips and quest wants, no defe...
- 2026-11-21 `afccecd32` m6/fight-stamina into master: a blow pinned only on a creature that can have struck her, a line sought before Harm Other, a shot drop held to where it was measured; the upkeep press and the buff reserve wait...
- 2026-11-21 `b4bee9444` m6/profile-prose into master: three ground-file source sentences corrected against the world copy (Fort Tethana's Worshippers take fire at 1.0, the outskirts' Shreth cold 1.42, the forest generator nests thr...
- 2026-11-21 `042bc28b1` m6/villa-comments into master: three villa comment counts corrected against the world copy (the Agent placed 34 times, 82.0 m from the lifestone, fourteen trade notes); comments only
- 2026-11-21 `53f22e165` m6/revitalize-hook into master: the fight's Revitalize only when its whole roll fits what she is missing (or under D88's floor); the hook before the bolt and the mana order agree on one target (closes TODO(m...
- 2026-11-21 `18a240997` m6/run11-fixes into master: a walk to a person arrives at reach (the Stonehold scrivener), the dance before running on (chip hits the race holds, an owed dance at the lull), one target at a time (the kill or...
- 2026-11-21 `3140f7bd3` m6/run12-fixes into master: the Barracks from 40 and the Armory from 50; a drain as an attack only when its whole give fits; the quest's person and the refresh's one gate; no walk inside an action; the walk'...
- 2026-11-21 `d229b7afb` m6/scroll-spell-comments into master: a scroll's spell is PropertyDataId 28 (Spell), not int property 28, in the scrivener catalog's comment and note; comments only
- 2026-11-21 `d885445d8` m6/solid-objects into master: every solid object is a body on the plan, outdoors and in rooms (docs/session.md section 130)
- 2026-11-21 `6f7af5ebe` m6/solid-objects into master: the touches were bumps, not stops; monsters are solid to her (comments and docs/session.md section 130 only)
- 2026-11-21 `306903faa` m7/maps into master: the dungeon maps, so the live bot's pack judgement can use the maps' reach and tick rules (DatSpotWorld.Chases, SpotRanking.Burst) with one owner
- 2026-11-21 `3da37ac86` master into m6/maps-into-master: the wand roll's Alchemy spend and the race against the kills (96751d84), before the maps go into master
- 2026-11-22 `9505393bc` master into m6/live-packs: the run 13 fixes and the sale in place (74c2cbb8), before the live packs and the hold go into master; their sections renumbered 141 -> 155 and 142 -> 156 (master took 141 to 154)
- 2026-11-22 `b75e9a960` m6/gate-prices-pick into master: the pick at its own price, docs/session.md section 163
- 2026-11-22 `de0438fa5` m6/want-over-line into master: a quest's wanted item no drop can bring under the load line is taken over it, docs/session.md section 157
- 2026-11-22 `30af99a6c` m6/steer-check-fix into master: the steer play check expects orders-off for a trip order
- 2026-11-22 `de8dd6c3a` m6/quest-ui into master: retail's quest page, contracts, journal and page list, docs/session.md section 158
- 2026-11-22 `3cce774f6` m6/real-bot into master: the real buff bot Koji and the bank, docs/session.md sections 170-175
- 2026-11-22 `9a3cc9912` m6/real-bot into master: the bot asks for tapers, she hands them over and buys hers back, the stand-in retired, docs/session.md sections 176-177
- 2026-11-22 `9035b4c46` m6/real-bot into master: the first live bank stop's two fixes, docs/session.md section 178
- 2026-11-22 `dcdfd147c` m7/instr-3 into master: M7 S0-S3, the model's instructions through the in-repo MCP
- 2026-11-22 `057f08a5a` m6/wave3 into master: five fixes from the sprint fault review and the owner's rulings of 2026-11-22, docs/session.md sections 190, 191, 192, 195 and 196
- 2026-11-22 `1d75aa96c` m6/wave5 into master: turns on the run and door run-through on by default; corner arcs fixed and still off, docs/session.md section 193
- 2026-11-22 `da7a93fbc` m6/wave6 into master: the fresh climb's trips, docs/session.md section 194
- 2026-11-22 `19dcba5dc` m6/retail-oracle into master: the retail oracle (the user's own client's collision functions called offline; the first two ports fixed to its precision) and the 231 ACE differences traced to ACE's own deviat...
- 2026-11-22 `42ba133ff` ui/map-page into master: the in-game map (F10, panel 16, gmMapUI): the map, the player and house markers, the coordinates, the sky's date and the 53 town notes read from the user's own exe and one retail date f...
- 2026-11-22 `889ba1a05` m7/bot-orders into master: the buff bot in the MCP (bot_status, bot_inventory with every item's full stats from his own examine, bot_report, and the owner role's bot_order: credit a character, drop any one i...
- 2026-11-22 `2c1dd4c8e` ui/map-page into master: the house query at login (the Action API asks once per world entry at the player's setup, as retail's CPlayerSystem::InitializePlayer does; the house tab no longer asks for itself) (...
- 2026-11-22 `64b672066` docs/notes-streamline into master: the notes for agents, audited and cut
- 2026-11-22 `fa679d10a` m7/instr-4 into master: M7 S4, the saved queue and restarts, docs/instructions.md section 16 S4
- 2026-11-22 `3cb14f586` docs/rules-refs into master: docs/autopilot-rules.md cites session.md sections 191, 194, 195 and 196 (it pointed twenty low); docs only, no build
- 2026-11-22 `7143dfb2e` m6/villa-survey into master: she buys villa 1423 at Mire Hill (the Town Network, the Sawato Portal and the Mire Hill Portal), the storage walk pinned per house, and the villa survey's harness
- 2026-11-22 `8a84d6b8d` m6/real-bot into master: master's two repository failures fixed (the bot's word a typed StationSpec.BesideBot, one comment reworded), docs/session.md section 201
- 2026-11-22 `e68edd63f` m6/real-bot into master: at the bot she stands back 10 m and turns her body to face just left of it, so the camera behind her shows it (interim framing; the owner's request in chat, 2026-11-22), docs/session...
- 2026-11-22 `5f10c46ce` m7/instr-5 into master: compiled town errands (go, get, buy, use, give, equip as one compiled quest per group segment), the owner's ruling 5 (a risk-only refusal becomes a named warning for an order), docs/i...
- 2026-11-22 `07c8e2277` m6/autopilot-hud into master: the autopilot HUD down the left of the screen, what she is doing and why in a player's words (right now, why, up next, goal, character, what happened), no jargon on screen, the...
- 2026-11-22 `596d92d05` m6/oracle-sweep into master: the retail oracle, and Lifestone's collision and motion the retail client's own bit for bit (docs/retail-oracle.md, docs/session.md section 197)
- 2026-11-22 `24df61b1c` m6/autopilot-hud into master: CLAUDE.md's rule for player-facing text (no jargon on the autopilot HUD, a plain sentence for every new move)
- 2026-11-22 `bc30143d7` m6/sprint16-fixes into master: sprint 16's two stops fixed, test hosts in the owner's light mode, and the four ready branches
- 2026-11-23 `32e0894e7` m6/autopilot-hud into master: the HUD names each quest and why it runs, up next stops calling a full supply short, and the task's time so far (docs/session.md section 212)
- 2026-11-23 `95a98ed08` m7/instr-6 into master: the hunt lease (an order to hunt a named ground until minutes of fight, kills, a level or a held count, then back to her own rung), docs/instructions.md section 16 S6
- 2026-11-23 `14367f3e8` m6/oracle-sweep into master: one collision, phase B done
- 2026-11-23 `368eed1fb` m6/sprint17-fixes into master: she never leaves home unbuffed, the fee's Platinum Scarabs bought at Uziz one lot a visit, and Run and Quickness weighed by the walking time they save
- 2026-11-23 `fc233bef8` m6/climb-no-cap into master: no time rule in the climb unless -Minutes is given
- 2026-11-23 `2742ee0de` m6/finish-before-stop into master: the level stop waits for the wand, the villa and the turn-ins a climb names, and a failed objective is set aside for one buff cycle instead of the run
- 2026-11-23 `ee1b2c761` m7/instr-7 into master: pins and keeps (the owner pins a piece so neither her own gear choices nor a model's order take it off; what an order buys or fetches, or the owner keeps, is never sold, dropped for r...
- 2026-11-23 `42412c54e` m6/ghost-pilot into master: one collision, phases C and D (the ghost of her body, the pilot that plans on it and plays the plan back, and an arrival at rest on the spot)
- 2026-11-23 `8d7d4f917` m7/instr-8 into master: the villa kind (a villa order runs the villa schedule's own next step at its own pace, never chains, waits by name while no step is due, and a model's order is never the one that buys...
- 2026-11-23 `c9c73a091` m6/retry-rest into master: the roll's Mastery Self is cast before the wand's roll, and a failed supply stop, the bot's fee stop and a lost crossing are tried again after one buff cycle
- 2026-11-23 `be5c36532` fix/villa-death-aside into master: a villa step a death took waits for her vitae
- 2026-11-23 `760df1c06` m6/record-size into master: a recorded climb plays at 1920x1080, as a watched one does
- 2026-11-23 `3b5314721` fix/villa-storage-pins into master: the villa storage trip leaves a pinned piece and a kept weenie with her
- 2026-11-23 `905c800d1` m6/cast-timing into master: automation casts wait for her hands to come back to Ready, so each spell lands at the end of its own hand raise
- 2026-11-23 `d48c1412f` ui/retail-gaps into master: the retail UI gaps
- 2026-11-23 `7dad169ba` m6/ghost-pilot into master: the pilot live (the ghost leashed as she is, long frames caught up a step at a time, a spot against a wall stopped short of)
- 2026-11-23 `a0d896849` m6/road-line into master: a line before every bolt on the road (a step for one, else no bolt paid into a hill), and the aggro-aware walk outdoors only
- 2026-11-23 `03d15beb9` m6/sprint18-fixes into master: she backs off from the bot after paying, the bot's casts wait for his hands, the villa's Sawato front clears its portal, her walking record and minutes survive a rung change, e...
- 2026-11-23 `c6aa459e0` m6/storage-batch into master: quest materials stay in her packs and come back from the villa chest before their errand, and the emitter-id cut is kept as retail (M5 D100) with its proof
- 2026-11-23 `d2bd3c4cd` m6/live-goals-batch into master: her goals, her quests' selection and progress and her villa chests' contents read live through the MCP
- 2026-11-23 `e936d9e5f` m6/batch-3 into master: the wand resumes from motes held in any form, a chest trip only when she is short, a stop cuts a hunt between kills, a door crossed on plain land is a doorway, a body blocks only at a...
- 2026-11-23 `7603ea66b` m6/batch-4 into master: the loot table per ground and the loot rule's floor from it, and her own buffing once she casts every spell the bot does
- 2026-11-23 `fdf39cc7f` m6/batch-5 into master: Arcane Lore spend agrees on worn pieces, heal to full in a travel lull, the race counts kills about to land, Mana Scarabs on the shopping list
- 2026-11-23 `dd63ab6af` m6/batch-6 into master: every trained skill gets at least 0.5% of the experience earned
- 2026-11-24 `7deb2da37` m6/walk-stall-winning into master: a walk held back while she wins goes on; a trip out that retreats sets its ground aside, not the run
- 2026-11-24 `fba844e78` m6/mcp-call-log into master: the MCP server logs every call and its answer
- 2026-11-24 `31658df8b` m6/hud-now-timer into master: the HUD times the current move in its heading; the heal before walking on leaves the HUD
- 2026-11-24 `f1517a175` m7/mcp-stats-storage into master: the MCP's stats and storage tools and tools/mcp-publish.ps1
- 2026-11-24 `1d99c1e20` m7/mcp-stats-storage into master: the help names the bot's folder by its option
- 2026-11-24 `e3fe276bb` m6/sprint20-fixes into master: the six sprint 20 faults (tour weighs seen targets, a blocked line holds one cast, a picked piece is kept from the sale, only a hit holds the trip, the pull needs a line, the n...
- 2026-11-24 `fbcf69fdf` m7/mcp-stats-storage into master: run stats in status.json and the MCP, storage reading and orders
- 2026-11-24 `98a046d6c` m7/mcp-stats-storage into master: stats names an unknown level
- 2026-11-24 `4ccc5e9eb` m7/mcp-stats-storage into master: the MCP reads the newest run and answers offline
- 2026-11-24 `d02e19139` m7/mcp-stats-storage into master: offline, the MCP reads her last picture in the world
- 2026-11-24 `b14bcfcee` m7/mcp-stats-storage into master: the evergreen MCP launcher
- 2026-11-24 `d26563d6c` m7/mcp-stats-storage into master: the desk keeps every sheet and her last in-world picture
- 2026-11-24 `55c6cfae0` m6/bank-inscribe into master: she inscribes what she banks, and Koji gives back by its words
- 2026-11-24 `2918260e5` m6/bot-short-goes-on into master: the climber's first bot stop goes on from a failure, and Koji's kit is a full stack of tapers
- 2026-11-24 `212ec51af` m6/bot-kit-merge into master: Koji's kit merges a top-up onto its stack in the side pack
- 2026-11-24 `99137eec3` m6/goes-on-typed into master: a station's going on after a failure is a typed field of its spec
- 2026-11-24 `bdb762f6f` m6/one-rung-ask into master: every request to the rung's owner carries the run's holds setting
- 2026-11-24 `9c2e42c4b` m6/fresh-fixes into master: the Worcer hunt and hold, her rest by the owner's rule, the villa from level 50, and no mana reserve
- 2026-11-25 `d6ae01ee7` m6/supply-hud into master: fifty of every scarab topped up at every shop, and the HUD in Prismatic Tapers
- 2026-11-25 `370f8b1bd` m6/walk-sprint20 into master: sprint 20's walking faults, the turn in place's strict rules and a shop walks' bench
- 2026-11-25 `ee124a106` m6/pilot-doors into master: the pilot at doors, the turn back to the line on the land, a shorter standing lead
- 2026-11-25 `e79623a18` m6/no-give-up into master: a run never ends for doing badly
- 2026-11-25 `ed07eab67` m6/pilot-doors-2 into master: the land carries no height in the pilot's line, short-reach doors, wall-side spots
- 2026-11-25 `8a779a1c2` m6/owner-batch into master: a lost focus bought back, the Pack swap and side column, cantrip armour stored and weighed as whole suits, looting that keeps only what she keeps
- 2026-11-25 `8b4f2ce2f` m6/try4-fixes into master: the pilot's shortcut check on an authored way, a home job before the walk out, a focus-less school's components kept for the stretch, a floor crossing beside a body
- 2026-11-26 `e45b914c0` m6/pilot-stairs into master: the pilot's line keeps its height on a raised door's stairs and deck
- 2026-11-26 `c06db960d` m6/try5-fixes into master: the cast waits for her hands, a stalled walk to a portal is ended, a hostile in a quest's lane is fought, a quest fight short of mana drinks or rests, a quest a level early before...
- 2026-11-26 `ec7608845` m6/fightback-supplies into master: a fight-back reads her supplies and leaves by the recall; combat scrolls are not held back for the villa
- 2026-11-26 `84ae2b1fc` m6/picker-levels into master: debuffs by their score on every creature at the level she holds, a failed way home that leaves her home stops at home, the Atlan wand from 60
- 2026-11-26 `f9a936309` m6/set-giveback into master: the set swap at the bot waits for the pieces given back, and a stale set plan is dropped
- 2026-11-26 `8af744554` m6/outdoor-fights into master: no top-off above 75% on a walk
- 2026-11-26 `dbbc6c4a3` m6/cast-cycles into master: each spell's cast seconds are its measured cast cycle
- 2026-11-26 `3f5f9ebfd` m6/pilot-agent-hall into master: the pilot's line ends in range of a goal that is a person
- 2026-11-26 `37659e952` m6/use-hand-over-people into master: a walk to a person hands over to the server's walk inside the station's use reach
- 2026-11-26 `f795a4b25` m6/approach-line into master: the way in counts only the creatures that turned on her; a first retreat out is tried once more
- 2026-11-26 `564eae1b9` m6/cantrip-keep into master: only useful great cantrips keep a piece; a Minor keeps nothing, and Loyalty and Salvaging never count
- 2026-11-26 `896b13b25` m6/stones-tusks into master: no more mana stones than the kit keeps; every held due tusk goes in on one visit
- 2026-11-26 `db53460c0` m6/line-approach into master: with no spot near for a line, she walks toward the target round the wall until her bolt has one
- 2026-11-26 `898375c1a` m6/element-vuln into master: the picker casts the vulnerability of the bolt's element
- 2026-11-26 `045d8c2d7` m6/wand-keep into master: a caster the experience spend works toward is not sold for sharing an element with the one she wields
- 2026-11-26 `4c26fa23f` m6/equip-in-place into master: an errand order that only equips what she holds runs where she stands
- 2026-11-27 `aac2436ff` m6/gear into master: the owner's gear page, pins with a lifetime and discards of what she carries
- 2026-11-27 `8074609ad` m6/wand-hunt into master: the Atlan wand's hunt waits for her base War Magic 290 and brings the tapers for all 16 motes
- 2026-11-27 `1c9aa7ec4` m6/doll into master: the gear page's Stats tab and doll view
- 2026-11-27 `c7a0e9492` m6/fight-walks into master: the fight's walk in the autopilot's game runs on the ghost pilot
- 2026-11-27 `8e6b1fa21` m7/walk-pictures into master: the dungeon picture draws a ground's walk, and the world walk's tours verb draws every dungeon ground
- 2026-11-27 `9fe0b07c0` m7/auto-ground into master: the dungeon solver, its generated grounds and the ranking's walked round
- 2026-11-27 `6a7355e07` m6/bank-held-wait into master: she waits for the buff bot's whole held list, not one fixed ten seconds
- 2026-11-28 `07b8c15a1` m7/derived-all into master: the fight's walk plans without holding the fight, the solver's longer way in and kit, and the self-buff cut-over (default off)
- 2026-11-28 `c8669653e` m6/climb-grounds-dir into master: climb.ps1 passes the generated grounds' folder to the game
- 2026-11-28 `d83105db6` m6/gear-storage into master: the gear page shows the put-away pieces' armour, with tickboxes and Discard all ticked
- 2026-11-28 `945adab36` m6/cutover-default into master: the taper rule on every ground (the self-buff cut-over on by default)
- 2026-11-28 `028c9842c` m6/minor-armour-store into master: no piece is kept for a Minor cantrip
- 2026-11-28 `eeea43c93` m6/doc-generated-hunt into master: instructions.md documents hunting a generated dungeon
- 2026-11-28 `f86a9f141` m6/hunt-until-tapers into master: a hunt until her tapers run low
- 2026-11-28 `f16e9814d` m7/derived-2 into master: ways in through other dungeons, the stair search's entrance caves, and the way-in proof walking each portal as the live hop does
- 2026-11-28 `2c1ed706a` m6/qwinnie-look into master: Qwinnie is created a woman with auburn pigtails
- 2026-11-28 `5a8db0ce6` m6/look-comment into master: no chat quote in ClimberLooks
- 2026-11-28 `dc5d7bc63` m6/look-policy into master: her look is data on her character policy
- 2026-11-28 `add601df8` m6/shot-entry into master: a bolt that would start inside a dungeon wall is blocked
- 2026-11-28 `2dde7648f` m6/lady-aerfalle into master: the Lady Aerfalle quest (easy) on demand, Lockpick on order, downgrade orders, the quest route check
- 2026-11-28 `d60d2a985` m6/macos-support into master: the tools and the backend also run on macOS (PR #1, Windows PowerShell kept working)
- 2026-11-29 `1b9d112d2` m6/fixes-1129 into master: the Atlan wand's hand-in, armour by useful cantrips with fillers at three Majors, and the Stinging Stone's cave
- 2026-11-30 `3c7c1dda6` m6/filler-bank into master: kept fillers go to Koji's bank, and only the kept ones
- 2026-11-30 `c7da6d377` m6/fixes-1130 into master: out of the robe at three lit Majors, and quest walks judged by progress and kills
- 2026-11-30 `5137f8006` m6/leather-keep-cap into master: one carried copy of each leather-set piece while the robe is worn
- 2026-11-30 `7f4b12cc0` m6/chat-answers-portal into master: typed commands answer in the chat under --clean-hud too
- 2026-11-30 `8cb7144f7` m6/robe-lore into master: out of the robe once her reachable lore lights three great lines, the lore bought
- 2026-11-30 `08c194ea2` m6/holtburg-front into master: the walk presses its keys again after a lost window focus
- 2026-11-30 `942242796` m6/bank-only-stop into master: a bank-only stop at the bot past the cut-over
- 2026-11-30 `5949b8ad8` m6/tapers-only into master: Prismatic Tapers and scarabs are the only components she buys
- 2026-11-30 `f80601b7c` m6/defence-loop into master: the walk phase's self-defence check answers as the pick does about a shot-dropped attacker
- 2026-11-30 `316465cd7` m6/lease-end into master: an ordered hunt's end waits for the lull as a stop does, 120 s at most
- 2026-11-30 `ef186e03f` m6/dungeon-fit-ways-in into master: generators that make generators, and empty maps say why
- 2026-12-01 `0dc464b7c` m6/one-rfw into master: one rating, Dora the live test character, and the rulings of M6 D146
- 2026-12-01 `8728ae736` m6/order-in-place-move into master: an order taken in place makes no top-up trip home
- 2026-12-01 `beecb271b` m6/launch-hold-binds into master: a ground held at launch binds at the way out under report-mode rung holds
- 2026-12-01 `eb00ec3ce` m6/dora-hop-supplies into master: Dora on any machine (the hopped ground's supplies and kit, her window on screen, full screen, high graphics, portable paths)
- 2026-12-01 `bdc9459e3` m6/ui-screen-scale into master: the UI scale follows the screen's own scale (D147)
- 2026-12-01 `b40fbde40` m6/t-lever-doors into master: the walk works a lever door (--lever-doors, off by default), and the walk proof sees them
- 2026-12-01 `353b6d6cb` m6/t-way-in-legs into master: the walk-in legs' causes (an entry front off the tile, a null facing in a short dead-end room, the land graph in the way-in search)
- 2026-12-01 `a67aa607e` m6/t-entry-use into master: a portal off her level (--hop-use-reach, off by default; the generator refuses such an entry), and a proof made by other walk code is refused as stale
- 2026-12-02 `2f1f2afde` m6/rule-fixes into master
- 2026-12-02 `3b0c17fba` m6/reprove into master
- 2026-12-02 `ed5145a60` m6/autopilot-ini into master
- 2026-12-02 `eb104395a` m6/merge-fix-recharge into master
- 2026-12-02 `da6f802c2` m6/qwinnie-quests-file into master
- 2026-12-02 `b40e0fa01` m6/d149-goal-126 into master
- 2026-12-02 `970c58e1d` m6/ini-display into master: stop level, time limit, loot, buff bot and pick in [Settings]; [Display] per system; --settings=<name>; quest word now; --autopilot-rung-holds removed
- 2026-12-02 `f82893973` m6/merge-fix-d149-test into master
- 2026-12-02 `cab8fa7a9` m6/dora-batch into master: Dora's batch tests (template, list, resumable runner, measure tool)
- 2026-12-02 `02297b47f` m6/dora-lists into master: Dora's level templates 40-120, the list generator (pc generated, mac hand grounds), the join, the trial's stop cap, fight-sim's portable paths
- 2026-12-02 `8fbf9ef39` m6/dora-vitals into master: Dora gets what she needs at the build's end (supplies at every keep after her buff pass, the game's start check run before the hand-off, the mod's vitals verb at the tie and the h...
- 2026-12-02 `448f2da66` m6/dora-vitals into master: Dora's second grant pass reads the experience her play earned as hers
- 2026-12-02 `34de12f8c` m6/dora-vitals into master: the fresh-character purge's bound is a backstop above a real backlog
- 2026-12-02 `99aad253c` m6/dora-vitals into master: Dora's build notes reworded
- 2026-12-02 `490572b20` m6/dora-measure-kills into master: Dora's measure reads the live log's wording
- 2026-12-02 `d82811544` m6/trip-home-town into master: a ground whose home is not Holtburg recalls to, and is at home in, its own town
- 2026-12-02 `bf2c08cc1` m6/dora-grant-start into master: under restock = grant the run's start tops up in place; Dora's build fits her stock under the burden line and grants her buff pass's needs
- 2026-12-02 `141281bfb` m6/dora-clear-pack into master: Dora's build clears what the pack rules would not keep before the supply fit, and grants no kit piece she cannot wear
- 2026-12-02 `d059fc363` m6/dora-fit-ace-line into master: Dora's granted start fits under the line where the game slows her
- 2026-12-02 `0241cac24` m6/dora-clear-pack into master: Dora's build trims supply held above a later fit's target
- 2026-12-02 `2d9bb86f5` m6/gear-kit-covered into master: the play gear stage reads the start audit's robe cover
- 2026-12-02 `a351fd797` m6/dora-portal-tie into master: Dora's build ties her Primary Portal Recall at her hop ground's portal
- 2026-12-03 `0070c0970` m6/race-busy-hands into master: the losing race's way out waits for the cast in flight
- 2026-12-03 `dad5e98e4` m6/dora-land-graph into master: Dora's launcher and batch runner pass the land graph to the game
- 2026-12-03 `09500ef12` m6/proof-server-objects into master: the way in's walk proof stands the server's placed objects, and a usable outdoor door in no doorway is its own doorway
- 2026-12-03 `ce2df63f4` m6/building-legs into master: jump and drop legs for walks into a building's rooms, behind --building-legs (off)
- 2026-12-03 `9360b7d44` m6/keep-scarab-peas into master: the six scarab peas are never dropped and leave the first file's drop list
- 2026-12-03 `f23f192b1` m6/keep-scarab-peas into master: the scarab-pea guard backed out; her settings file decides
- 2026-12-04 `6c95f95dc` m6/dora-measure-kind-bar into master: Dora's measure gains seconds a kill and damage a second per kind, each kill counted once
- 2026-12-04 `f321924d5` m6/sim-plays-her-picks into master: the simulator's war pick under the client's level cap, and --element for a ground's one line
- 2026-12-04 `1728834d9` m6/dora-measure-solo into master: Dora's measure proves one at a time, counts spell hits, times damage in contact, compares the plain seconds and gives the simulator the ground's element
- 2026-12-04 `d11582657` m6/dora-measure-reads-pick into master: the measure reads the simulator's capped pick and its element line
- 2026-12-04 `28b4b75e4` m6/dora-measure-like-for-like into master: the measure judges the kill with her own spell, drops the ground element, times damage in contact to the kill
- 2026-12-04 `ac2d764ce` m6/dora-measure-packs: Dora's measure judges packs by the time to clear them
- 2026-12-04 `eee607586` m6/sim-live-lines: the simulator picks the live fight's lines at each creature and plays the opener
- 2026-12-04 `7d6372131` m6/sim-pack-fights: the simulator's tie keeps the line in hand, its kill runs from the first try to the strike, the opener sees the distance, and pack fights play the live clock, start vitals and the opener...
- 2026-12-04 `e5a21e8a7` m6/dora-measure-unbiased: Dora's measure finds every other creature, stratifies seconds a kill by casts, counts casts at the guid and passes the live inputs to the simulator
- 2026-12-04 `d40ef8f1a` m6/sim-attack-rate: the simulator reads its damage on her over Dora's live contact spans
- 2026-12-04 `522f8d45a` m6/sim-casts-a-kill: the measure stratifies on bolts, and the simulator plays her lone kills from their live starts
- 2026-12-05 `2a58d6fd4` m6/sim-dmg-all: the measure reads a kind's damage on her over every kill, alone and in packs
- 2026-12-05 `395f9ec7a` m6/sim-ravener: emergency-opened kills keep their starts, and the log sorts stably
- 2026-12-05 `c27ceddff` m6/sim-pack-dmg: a pack kill that meets a creature of its name on her outside its own span is left out
- 2026-12-05 `b5f154e6c` m6/walk-stops-route: walk stops judge progress by the route metres left, not the straight line
- 2026-12-05 `aa929ed78` m6/colossus-pedestal: both foundry pedestals proved as doors the route crosses, on the real rows
- 2026-12-05 `3a7bd2f09` m6/lever-reach: a lever is measured from where her body stands, not from the server's last echo
- 2026-12-05 `7c19e0c03` m6/dora-build-guard: every no-build launch checks the build's source stamp against the checkout
- 2026-12-05 `dbbcf195c` m6/gen-holdspot: the hold spot honours the whole no-go set, and the cells behind a door the server places locked are closed
- 2026-12-05 `4e1a927a4` m6/room-fronts: a way-in front turned toward the room's way in, stairs a probe misses found again, and a stairwell door cell no ledge
- 2026-12-05 `ea50ce6bd` m6/gen-plates: the generator writes a dungeon's plates section from the data, and a walk that must cross a plate is refused naming its harm
- 2026-12-05 `43f9dd884` m6/plate-crossing: the plate witness knows a spell only by its whole name, and a priced plate crossing behind --plate-crossing (off)
- 2026-12-06 `483904fc9` m6/leave-by-recall: a ground whose only failing walk is the way back over a plate is one she leaves by Lifestone Recall, behind --leave-by-recall (off)
- 2026-12-06 `cbb782570` m6/leave-by-recall: the leaving-by-recall paragraph quotes no one
- 2026-12-06 `8e69942d8` m6/leave-by-recall: the re-prove counts a ground she leaves by recall as standing and names the option it needs
- 2026-12-06 `7bde40e24` m6/reroute-per-group: The wake rule walks round each group once a leg, known by its members; --walk-losing-group=wall (off) makes a group she does not take a wall and leaves by the leg's retreat when no way...
- 2026-12-06 `81dc01c79` m6/wielded-incoming: The live reads price a creature over the outcomes of its arms: a wielded-treasure kind's derived incoming
- 2026-12-06 `192a3537e` m6/arrival-walk: The fight walk plans its legs at the runner's speed; a cut-off hold and a line-less target end by name
- 2026-12-06 `db39c9bf5` claude/nostalgic-gagarin-6f4cc6: the fight's decider prices its opener and the bolts it saves on one footing, so a winning opener is kept
- 2026-12-06 `a63d5e914` m6/gate-scrolls-early: A gate's scrolls are bought at the first town stop that pays them, and the rung is read again at home after her pass
- 2026-12-06 `2855230ec` m6/light-town-stock: A town stop away from home is made only for a line under its trip line; the trip's notes are bought at the counter the buy walk already visits
- 2026-12-06 `c37bc84c1` m6/loot-queue: The corpse open waits behind the action in hand: a Use goes when ACE would take it, not into its busy answer
- 2026-12-07 `2d4229764` m6/retreat-read: The race counts the ones of a kind attacking her, not every one standing within 40 m
- 2026-12-07 `2958b1b9a` m6/villa-test-flake: The scripted world's level stamp is its own, so parallel tests no longer drop a level it sets
- 2026-12-07 `952308a17` m6/walk-retreat-route: A race lost where every route passes keeps the cheaper route, not the far longer one
- 2026-12-07 `eb732bbef` m6/learn-plan-once: A trip makes its learn plan once, for the rung she hunts next
- 2026-12-07 `283f18d2d` m6/quest-gated-portal: A portal that asks a quest is checked before the walk, and an errand's walk tries go on across a rung move
- 2026-12-07 `24a33f90e` m6/armory-heal: the race with her heal in flight is read at its landing, the retreat line counts the ones on her, and her armour counts what she wears under the robe as ACE layers it
- 2026-12-07 `4e552d1b4` m6/koji-reset: Koji is reset with a re-created Qwinnie (tools/koji-reset.ps1, CLAUDE.md Accounts)
- 2026-12-07 `52ef64b71` m6/close-vuln: Her damage lines go on her cast's own target, not the nearest creature of that name, so a tusker beside her target no longer reads hurt and loses its vulnerability (TODO(m6-dealt-by-name) closed)
- 2026-12-07 `68d39abc3` m6/armour-keep: the bank's room is read before she offers (on), and the outfit score, the whole-outfit search and the bounded gear keep (off), with Dora's report and acting proof
- 2026-12-07 `c931a3415` m6/kit-and-loot: Koji's kit merges or moves into a side pack with room, and Dora's launcher always loots
- 2026-12-07 `5f9e0de18` m6/bot-sidepack: Koji files what he receives by the kit's one pack rule (merge onto a stack with room, else a side pack with a free slot), so nothing strays into his bank
- 2026-12-07 `8e1b7fbeb` m6/trip-plan: a trip answers which rung, which ground, what to sell and which level she holds once, and every part of it uses that answer
- 2026-12-07 `52dc4a1d4` m6/hud-truth: the autopilot panel says what the deciding code judged, shows the run's progress and every supply with its rule, and the chat defaults to the owner's size
- 2026-12-07 `18641b6a0` claude/elated-faraday-f0099d: the rating opens, rests and heals with the levels her fight casts at its own chance
- 2026-12-07 `2f5b856f1` m6/held-level: one read of the level of a line she holds, so a level over the plan's serves it and no scroll under it is bought
- 2026-12-07 `53ddd710a` m6/one-lull: one lull read, no hit heard in 10 s, for the trip's wait, the keeper's pass and its end
- 2026-12-07 `673bab7cf` m6/walk-group: --walk-group (off by default): a creature chasing her is judged with the group its fight brings
- 2026-12-07 `ad63a7039` m6/fight-refill: no Revitalize behind the vitals policy's bolt, and every fight casts the bolt level at the fight's own chance
- 2026-12-07 `4d4729918` m6/town-sale: --autopilot-town-sale (off by default): she sells at every stop at home, with no trip of its own; 150% stays the hunting pickup limit
- 2026-12-07 `cbeebb3fb` m6/portal-run: --walk-portal-run (off by default): on a walk to a portal under 50 m of route away she runs in instead of standing to fight; one read, every stop site asks it
- 2026-12-07 `2818bae8a` m6/dora-options: Dora's launcher passes game options by -GameOption, checked against the catalog and her build's own options
- 2026-12-07 `e498d466a` master fd75ab56a into m6/ki-sale (the flips: the town sale and the portal run on by default)
- 2026-12-07 `46cb3b849` 'm6/ki-race' into m6/ki-tonight
- 2026-12-07 `88b32ad55` 'm6/ki-portal-front' into m6/ki-tonight
- 2026-12-07 `1c61da6e1` 'm6/ki-errand' into m6/ki-tonight
- 2026-12-07 `98ed259c8` 'm6/giveback-wear' into m6/ki-tonight
- 2026-12-07 `8c7fc5050` 'm6/sale-asks-score' into m6/ki-tonight
- 2026-12-07 `e28241591` 'm6/ki-drain' into m6/ki-tonight
- 2026-12-07 `e31f3c217` 'm6/ki-home' into m6/ki-tonight
- 2026-12-07 `447178f16` 'm6/ki-race' into m6/ki-tonight
- 2026-12-07 `0ef605912` 'm6/ki-walk' into m6/ki-tonight
- 2026-12-08 `79f2e26ca` m6/outfit-outdoor into m6/armour-overhaul
- 2026-12-08 `1ef622168` m6/fill-empty-slots into m6/armour-overhaul
- 2026-12-08 `f0a139cac` m6/outfit-armour into m6/armour-overhaul
- 2026-12-08 `698318cdc` m6/outfit-field into m6/armour-overhaul
- 2026-12-08 `715226bbc` m6/gear-discard into m6/armour-overhaul
- 2026-12-07 `0386312b5` 'm6/log-truth' into m6/reset-m6r7
- 2026-12-08 `411ac9e23` 'm6/walk-shot-trust' into m6/levels-10-20-fixes
- 2026-12-08 `b242bec17` m6/gear-marks into master: the gear page marks cantrip tiers and whether a piece's spells work, and lists the cantrips in effect
- 2026-12-08 `a4d0d8a2f` m6/gear-cantrips into master: the gear page puts her cantrips first, and everything she holds in one list
- 2026-12-08 `f41432e92` m6/gear-pages into master: the gear page reads a long armour sheet whole, and remembers what a piece held
- 2026-12-08 `5150bc2d1` m6/hud-truth into master: an order to wear, buy or use an item reads by the item's name on the autopilot panel
- 2026-12-08 `7c02b3973` m6/gear-pages into master: the gear page logs a read without its answer
- 2026-12-08 `a74a2e5bb` m6/fight-dance into master: the vitals policy casts Revitalize Self before the press, over the duplicate batch it is built on
- 2026-12-08 `225f9820e` m6/fight-mana-stall into master: the emergency and the mana order hand over only to who can act, no rest beside an attacker, and a retreat leaves only when its recall is paid
- 2026-12-08 `a325aa993` m6/finalization into master: the one list of what is open in M6 (D150) and the owner's rulings on it (D151)
- 2026-12-08 `ad8955b06` m6/dup-cheap into the finalization's first batch (L-1)
- 2026-12-08 `45f66085f` m6/dup-quest-mana into the finalization's first batch (L-1)
- 2026-12-08 `02c168acc` m6/fin-dead-options into the finalization's second batch
- 2026-12-08 `7fa06a08e` m6/fin-fold-drain into the finalization's second batch
- 2026-12-08 `553e9afe4` m6/fin-docs-c into the finalization's second batch
- 2026-12-08 `d77acc2f7` m6/fin-way-out-potions into the finalization's second batch: F-1118 and F-0167
- 2026-12-08 `588ffd415` m6/fin-r4-sweep into the finalization's third batch
- 2026-12-08 `593fb21ac` m6/fin-fold-chance into the finalization's third batch
- 2026-12-08 `32cc74f41` m6/fin-fold-vitals into the finalization's third batch
- 2026-12-08 `06b41a996` m6/fin-dead-1128 into the finalization's fourth batch
- 2026-12-08 `8be6b6c09` m6/fin-stamina-step into the finalization's fourth batch
- 2026-12-08 `9f41b16bd` m6/fin-fold-recall into the finalization's fifth batch
- 2026-12-08 `51e38bee1` m6/fin-bolt-s1 into the finalization's fifth batch
- 2026-12-08 `7df89f975` m6/fin-bolt-s2 into the finalization's sixth batch
- 2026-12-08 `096b1c300` m6/fin-bolt-s3 into the finalization's sixth batch
- 2026-12-08 `5cd6deed6` m6/fin-fold-refusals into the finalization's seventh batch
- 2026-12-08 `72262cec1` m6/fin-fold-consts into the finalization's seventh batch
- 2026-12-08 `87634c0f0` m6/fin-walk-s1 into the finalization's seventh batch
- 2026-12-08 `6c1307088` m6/fin-walk-s2 into the finalization's seventh batch
- 2026-12-08 `5597ac87e` m6/fin-walk-s3 into the finalization's eighth batch
- 2026-12-08 `4b3a1d641` m6/fin-stamina-s34 into the finalization's eighth batch
- 2026-12-08 `9acd52e4d` m6/fin-mem-s2 into the finalization's ninth batch
- 2026-12-08 `98307f1eb` m6/fin-supply-s2 into the finalization's ninth batch
- 2026-12-08 `688790c6d` m6/fin-settings-log into the finalization's ninth batch
- 2026-12-08 `46e059287` m6/fin-supply-s4 (with s1) into the finalization's tenth batch
- 2026-12-08 `5116d1dce` m6/fin-supply-s3 into the finalization's tenth batch
- 2026-12-08 `156248ee1` m6/fin-quest-s1 into the finalization's eleventh batch
- 2026-12-08 `ba599f45e` m6/fin-quest-small into the finalization's eleventh batch (the written ratchet table kept as on master)
- 2026-12-09 `aae85d262` m6/fin-list-cut into the finalization's twelfth batch
- 2026-12-09 `e68df7e91` m6/fin-popups into the finalization's twelfth batch

## 9. Open TODOs

### TODOs closed (taken out of the plan's section 9 on 2026-11-22)

**What was checked, and only that.** A name left section 9 when no tracked file under `src/`, `tests/`, `tools/` or
`server/` held it (the working copy at 2c1dd4c8) and its row was closed or placed on a finished item (items 0 to 7).
That the tag is gone is the whole of the evidence: whether the work was done, re-named or re-placed is in the item's
own block under 9.1 below. Six of the names had a tag in the code that has since been removed (`g4-chat-focus`,
`m5-stuck-spot-patch`, `m5-autopilot-fight-stop`, `m6-holding-jump`, `m6-cavern-habitat-walk`,
`m6-holding-tie-first-visit`, the last closed as impossible by D51); the others had no tag at the planning commit
c6b4221a either, so they were rows of the plan only.

**The names, by the row they left.**

- **The row "Closed at M5's end (the record)", moved whole:** `g4-chat-focus`, `m4-death-trip-heal-resume`, `m4-decoy-bonded-flag`, `m4-decoy-value-unknown`, `m4-combat-map-keys`, `m4-hunt-band-empty`, `nav-creature-radius`, `nav-creatures-indoor`, `nav-indoor-steering`, `wayfind-indoor`, `d25-server-object-host`, `cam-fov-resize`, `m5-8-login-walk-and-frames`, `m5-login-unknown-events`, `journey-portal-per-ground`, `m5-logistics-step-off`.
- **Close candidates (item 0's sweep):** `m5-6-allsizes-flake`, `m5-2-leg-logic-copies`, `renald-front-room-point`, `m5-fps-uncapped`, `m5-recording-growth`.
- **Measured from the long run:** `m5-run-payback-live`.
- **The tests (item 0):** `m5-offline-walkcheck-rate`, `offline-walkcheck-flake`, `m4-test-weight`, `forced-no-unjudged`.
- **Spells, credits and the fight by band (item 1):** `m6-carried-scarab-restock`, `m5-level-floor-check-cost`, `m5-ring-pull`, `m4-ring-target-not-acquired`.
- **Gear, loot and logistics (item 2):** `m5-gear-verdict-grant-aware`.
- **The grounds (item 3):** `m5-splash-kill-respawn`, `m5-2-d46-residues`, `m5-2-fidelity-citations`, `m5-2-walkable-record`.
- **Travel and the wayfinder (item 4):** `m6-travel-spell-formulas`, `room-route-doorway-zigzag`, `m5-8-approach-obstacles`, `m5-stuck-spot-patch`.
- **Death, defence and the autopilot (item 6):** `m5-death-tally-resume`, `m5-autopilot-fight-stop`, `m5-7-chat-controls-robust`.
- **New at planning:** `m6-holding-tie-first-visit`.
- **New in item 3:** `m6-holding-jump`, `m6-cavern-habitat-walk`.

Of the moved row's names, four have no tag in the code (`g4-chat-focus`, `m4-decoy-bonded-flag`, `m4-decoy-value-unknown`,
`m5-login-unknown-events`); the other twelve still appear there.

**The rows, the paragraph and the bullets as they stood** (unchanged; the plan now holds each without the names above).

| Area | Rows | Placed |
|---|---|---|
| Closed at M5's end (the record) | the M4 rows closed by M5 (`g4-chat-focus`, `m4-death-trip-heal-resume`, `m4-decoy-bonded-flag`, `m4-decoy-value-unknown`, `m4-combat-map-keys`, `m4-hunt-band-empty`, `nav-creature-radius`, `nav-creatures-indoor`, `nav-indoor-steering`); `wayfind-indoor`, `d25-server-object-host`, `cam-fov-resize`; `m5-8-login-walk-and-frames`; `m5-login-unknown-events`; `journey-portal-per-ground`; `m5-logistics-step-off` | closed (M5's evidence) |
| Close candidates | `j4-hunt-character` (the mage's stations, M5 item 3; tag at `JourneyStations.cs:653`), `m4-creature-level` and `m4-forest-cells` (the profile carries both, M5 item 2; tags remain), `m5-autopilot-key-unwired` and `m4-autobuff-key-unwired` (M5 D145 retired the keys; the second closed in item 6, D66), `m5-hero-budget` and `m5-hero-ring-diamond` (the hero is cut, M5 D158), `m5-6-allsizes-flake` (not seen since item 6), `m5-2-leg-logic-copies` (no tag left), `renald-front-room-point` (M5 D120 walked the den's vendors live), `m3-ui-step-gc-margin` (the 606-minute run and M5 D151's heap setting), `m5-log-triple`, `m5-fps-uncapped`, `m5-recording-growth` (M5 item 0 c3 and item 7: one log, `--max-fps`, recording off) | item 0's sweep |
| Measured from the long run (D32, §8) | `m5-run-payback-live` (closed: 5.59 M XP/h, walking 12.6-27.3%; `RunPayback.Soak`'s 0.27 and 5.7 M stand); `m5-batch-figures` and `m5-leave-refresh-bound` (measured: a batch line about 2.0 s against 1.5, the leave bound never hit, its worst 17.7 s against 120, the trip seed about 85 s against 120: the constants change in item 1) | closed / item 1 |
| The tests (the Timing tier, M4 D8) | `m5-indoorsteering-alloc-flake`, `m5-buffcycle-k5-flake`, `m5-pathplanner-km-timing-flake`, `m5-ambientscan-cadence-flake`, `m5-spellpage-timing-flake`, `m5-soakline-alloc-flake`, `m5-manaorder-alloc-flake`, `m5-offline-walkcheck-rate`, `dynamic-lights-alloc-flake`, `collision-streamer-settle-flake`, `offline-walkcheck-flake`, `m4-timing-tier-candidates`, `m4-test-weight`, `AccountNameLogTests` R14, the `MageSpellBarsDatTests` label, `forced-no-unjudged` | item 0 (slice t) |
| Spells, credits and the fight by band | `m6-carried-scarab-restock`, `m6-scroll-read`, `m5-learn-spell-data`, `m5-learn-vendor`, `m5-scrivener-distance`, `m4-vendor-approach`, `m5-logistics-xptable`, `m5-mage-level-credits`, `ground-plan-family`, `m5-level-floor-check-cost`, `m5-ring-pull`, `m5-ring-seed`, `m4-ring-target-not-acquired`, `m5-war-pick-radius`, `m5-war-pick-data`, `f10-picker-data`, `f10-debuff-levels`, `f10-incoming-per-attacker`, `f10-debuff-gesture`, `f10-stamina-drain-line`, `f10-stamina-drain-row`, `f11-baseline`, `f11-unknown-kind`, `f16-drain-one-supplies`, `f19-drain-wind-up-seconds`, `f23-guard-nothing-paid`, `f23-refresh-abort`, `m5-drain-magic-defence-formula`, `m5-drain-target-stats`, `m5-drain-resistance-mods`, `m5-drain-cast-time`, `combat-mode-guard-problem`, `fight-target-radius`, `opener-unknown-line`, `moveto-parented-target` | item 1 |
| Gear, loot and logistics | `m4-caster-value`, `m5-no-caster`, `m5-query-item-mana`, `m4-gear-mana-reactivate`, `m5-self-equip-death-rewear`, `m5-self-equip-element`, `m5-self-equip-skill-formula`, `m5-self-equip-wield-type`, `m5-keep-aside-spell-name`, `m5-dequip-fallback-full`, `m4-appraise-fail-live`, `m4-vendor-issellable-wire`, `m5-loot-buyprice-wire`, `m5-loot-value-unknown`, `m5-loot-approach-trace`, `m5-loot-walk-for-los`, `m5-loot-walk-back-walk`, `m4-pickup-merge`, `m4-loot-merge-stacks`, `m5-resupply-kept-list`, `m5-resupply-refusal-text`, `m5-stone-field-refill`, `m5-stone-short`, `m5-pack-short`, `m5-side-packs-use`, `m5-8-pack-capacity-unknown`, `m5-note-merge`, `m5-trip-failed-continue`, `m5-gear-verdict-grant-aware` | item 2 |
| The grounds | `m6-ground-fields`, `m6-ground-live-facts`, `ground-draft-delay`, `-tick`, `-link-profile`, `-link-outside`, `-nested`, `-scatter`, `-arrival`, `-home`, `-portal`, `-vendors`, `-vendor-price`, `ground-multi-landblock`, `cross-landblock-rooms`, `ground-slot-dead-at-start`, `ground-respawn-unseen` (closed by docs/session.md section 153: a slot is back at its due time by ACE's rule), `m5-splash-kill-respawn`, `m3-cast-projectile-attribution` (the splash kill's attribution), `m5-avoid-creature-reach`, `f10-target-attributes`, `f10-target-stamina`, `f11-swing-seconds`, `f11-maxhealth-formula`, `f20-floor-unknown-health`, `m5-2-d46-residues` (`GroundTour.ReturnMarginSeconds` is still the den's 60 s constant), `m5-2-fidelity-citations`, `m5-2-walkable-record` | item 3 (M6 3 doc, §9 "New in item 3": `f10-target-attributes` and `m6-ground-fields` narrowed; `f11-swing-seconds` and `f11-maxhealth-formula` still open by name) |
| Travel and the wayfinder | `m6-travel-spell-formulas`, `m5-floor-travel-spells`, `m5-portal-retie-route`, `m6-first-tie-walk`, `m6-tethana-supplies`, `m6-monyra-stop-point`, `m6-ecutha-stop-point`, `m5-lifestone-point-other-towns`, `m5-6-recall-anim-length`, `m5-vendor-unreachable`, `nav-water-corner`, `nav-static-footprint`, `nav-sight-no-physics` (the statics half), `placement-cell-edge`, `room-steps`, `room-route-doorway-zigzag`, `wayfind-indoor-default`, `m5-8-approach-obstacles`, `m5-moveto-stuck`, `m5-stuck-spot-patch`, `hunt-crossing-stall`, `m4-journey-ground-height`, `m4-journey-buffed`, `m4-travel-failure-unnamed`, `f19-trip-path-geometry`, `renald-stand` | item 4 |
| Death, defence and the autopilot | `m5-death-corpse-runner`, `m5-death-older-corpse`, `m5-wing-death-recovery`, `m5-death-tally-resume`, `m5-death-rearm-standalone`, `m5-fight-death-midrun` (the retreat rule), `m5-defend-walk-to`, `m5-defend-attacker-unseen`, `m5-defend-loot-first`, `m5-defend-step-spots`, `m5-station-defend`, `m5-attacker-reach`, `m5-station-where-home`, `m5-audit-corpse-in-view`, `m5-audit-kit-restock`, `m5-audit-kit-unread`, `m5-audit-restock`, `m5-autopilot-chat-missing`, `m5-autopilot-fight-stop`, `m5-autopilot-reason`, `m5-autopilot-stop-recall`, `m5-autopilot-test-chat`, `m5-autopilot-test-key`, `m6-chat-controls-robust` (= `m5-7-chat-controls-robust`), `m5-autopilot-ui-reconnect`, `m5-8-orphaned-login`, `m6-resume-loot-queue` | item 6 |

**New at planning:** `m6-ladder-move-on` (the move-on rule, item 0), `m6-vii-loot-rule` (item 1), `m6-island-water-run`
(item 4), `m6-holding-tie-first-visit` (item 11), `m6-atlan-mana-recharge` (item 2's caster mana rule, item 8's wand),
`m6-rates-file` (the optimizer, §2.1), `m6-local-model-seam` (deferred by D14 until the owner grants an exception; M7
if never).

- **Narrowed, still open:** `m6-ground-fields` (entry, exit, the kill-first role and the target stats are built by a1; variants, damage multipliers, spawn models, hazards, interactables, vendor roles and the return route are open): M7 or the owner. `f10-target-attributes` (the readers are a2's; open only where a profile gives no attributes for a creature): M7 or the owner. `f11-maxhealth-formula` (narrowed to the Endurance slope, 0.5, that Frailty uses): M7 or the owner. `m6-ground-damage-types` (narrowed to a ground none of whose targets gives damage types): M7 or the owner. `m5-drain-magic-defence-formula` (closed for the den by a2, the Guard at 400 and 244; open for a profile hand-written with init levels): M7 or the owner. `m6-kit-account-formula` (narrowed to the kit callers that pass no `holdsFocus`, F1 and F3's list): item 6. `m6-holding-tie-first-visit` (re-scoped: the Holding's portal is NoRecall, so there is no tie; the item owns the cost of each trip): item 11.
- **Still open, placed by the item:** item 4 (walks and travel): `m6-burrow-walk`, `m6-cave-doorway-0113-0114`, `m6-abode-walk`, `m6-abode-pockets`, `m6-holding-walk`, `m6-holding-pockets`, `m6-holding-jump` (a jump leg is a checkpoint question), `m6-quarters-walk`, `m6-cavern-doorway-0207-0206`, `m6-cavern-doorway-020F-020E`, `m6-cavern-habitat-walk`, `m6-island-vendors`, and the re-draft that swaps `m6-cave-rung-swap` back (the cave rung sits on the Cavern until then). Item 6 (the kit callers and the autopilot): `m6-kit-account-gap-text` (the gap message now carries its TODO name, 3-R14), and the autopilot's full-audit judge, which builds without `DamageTypesOf` (`AutopilotScenario.FullAudit.cs`; no TODO name yet). Item 11 (the Holding): `m6-holding-plates` (18 Tusker's Friend plates strip buffs; no hazard field), `m6-holding-spell-vii-crossing` (the den's rule casts VII from 100; the ladder's crossing is 123), `m6-holding-tie-first-visit` (above).

### 9.1 The sweep at planning (D32, 2026-11-01)

*The planner's sweep of 2026-11-01, and after it each item's block of names closed, re-placed and new. New per-item blocks are appended at the end of this section.*

LM4 did not run (D32), so the planner made its pass: every `TODO(<name>)` in `src/`, `tests/` and `tools/` (696 names)
against the table above, and each close candidate read at its tag. Item 0 lands the tag edits (comments and guard texts
only, no behaviour; a test's asserted string changes with its guard) and records each closed row in §8.

**The close candidates, judged.**

| Name | Verdict | Evidence | Tag edit (item 0) |
|---|---|---|---|
| `j4-hunt-character` | the mage's half closed (M5 item 3's stations); the rest is a correct refusal of a fighter station with no fighter template: **M7** (D8) | `JourneyStations.cs` `Hunt` (the `NotSupportedException`) | none |
| `m4-creature-level` | **open, item 3**: the level is still not read from the wire; the hunt's table and each profile's creature table are the source. Closes when every ladder ground's profile carries its creatures' levels with their SELECTs (D28) or the appraisal's level is read | `WorldObjectTable.cs` (the band's skip), `HuntGround.cs`, `HuntScenario.cs` | none |
| `m4-forest-cells` | **closed** | `HuntGroundDatTests` (all 33 cells dry and flat); `HuntGround.cs` and the test cite it as closed | the two citations drop the `TODO(` wrapper |
| `m5-autopilot-key-unwired` | **closed**: the play host wires the button | `AutopilotHost.cs` (`tools.ToggleAutopilot = button`), the play check `the-play-host-installs-the-autopilot-dial-...` (`PlayChecks.Tools.cs`) | the guard's text in `ToolsPanel.cs` drops the wrapper (it stays as the guard for a host without the dial) |
| `m4-autobuff-key-unwired` | **closed in item 6 (D66)**: `RebuffDriverHost.WireKey` (RebuffDriverHost.cs 134-143) is installed by `PlayMode.cs` 286, so Pause reaches the auto-buff toggle in the play host; a host without the rebuff driver logs the warning, which now names it (M6 6 MD1) | `LifestoneHotkeys.cs` (the property, the warning), `LifestoneHotkeysTests` (the pin) | none beyond the warning's text |
| `m5-hero-budget` | **closed** (no work): a note on a value never spent; the hero's form is D9's | `JourneyPlans.cs` (the hero mage's budget) | the comment drops the wrapper |
| `m5-hero-ring-diamond` | **open, item 1**: the hero plan's ring row fails `ground-plan-gap` (M5 3-R18); the spell plan by band takes the ring, with `m5-ring-pull` and D12's Diamond floor | `JourneyStations.cs` (the gear station's ring argument) | none |
| `m5-6-allsizes-flake`, `m5-2-leg-logic-copies`, `renald-front-room-point`, `m5-fps-uncapped`, `m5-recording-growth` | **closed** by M5's record; no tag in the code. The flake reopens under its name if seen | m5-plan.md §9 (the hosts' and the sizes' rows, 2-R14); M5 D120 | none |
| `m3-ui-step-gc-margin` | **closed**: the 606-minute run held p99 16.67 ms from the first hour to the last with `godot_errors=0`, on M5 D151's heaps | the long run's `report.txt`; `NoGcWindow.cs` cites it | the citation drops the wrapper |
| `m5-log-triple` | **closed** | `LogCopies.cs`, `--log-copies` | none (citations only) |

**Closed rows whose citations still read as TODOs** (item 0's tag edits, beside those above): `m5-loot-floor-measure`
(`MageLootRules.cs`), `m5-soak-tallies` (`OptionCatalog.Play.cs`), `m5-nav-one-waypoint` (`LegFaultGuard.cs`),
`m5-7-journey-mage-level` (`BuildStations.cs`, `JourneyStations.cs`), `m5-autopilot-checkpoint` and
`m5-autopilot-reconnect` (`AutopilotLegRunner.cs`, "closing ..."), `q5-loader-thread-safety`
(`RenderSurfaceRecordTests.cs`, "resolved"). `st16-exit-quest` is closed and its test asserts the name's absence: no edit.

**The names §9's table did not hold.** Of the 696, 272 are in the table by name or family. 373 more are older
milestones' names kept in their own plans or in the topic registers (`docs/session.md`, `docs/retail-ui.md`, the M2-M4
plans): they stay as those place them, and are M7 by default under the stand-in rule (a slice whose code they sit in
takes them). 51 were in no document at all; they and the M5 names that matter to the ladder are placed here:

| Placed | Names |
|---|---|
| item 0 (a3, the Academy `Winnie` walks; t, the flakes) | `st16-academy-start`, `st16-exit-wing`, `st16-moveto-settle`, `st16-refused-where`, `st16-quest-restore`, `st16-unmatched`, `st16-which-portal`, `m4-p5b-build-character` and `m4-p5b-build-dats` (build-verify needs a build for `Winnie`), `loopback-start-frame` (a fresh character's start frame), `m4-headless-digest` (a loopback flake: slice t) |
| item 1 | `m5-platinum-stock` (the loud stop the buy-trip replaces, D12), `m3-buff-transfer-row`, `m3-stamina-regen-rate` (the vitals by band), `m5-hero-ring-diamond` |
| item 2 | `m4-vendor-old-pwd` (a vendor list in the old form fails loud; the island's vendors are read with it) |
| item 4 | `m4-travel-no-reason`, `m4-journey-den-graph` (the planner's dungeon station beyond the den) |
| item 6 | `m5-autopilot-death-unscripted`, `m4-autobuff-key-unwired`, `m4-mode-watch`, `m4-corpse-run-range`, `m4-death-start-at`, `m4-valuable-bonded-flag` |
| item 11 (gate D's soak) | `arrival-warmup`, `particle-pipelines` (the warm-ups' named failures at a new ground's arrival) |
| M7, the fighters (D8) | `m4-archer-resist-cold`, `m4-fighter-components`, `m4-frost-arrow-burden`, `m4-magic-skill`, `m4-template-vital`, `m4-missile-sight-spot`, `m4-playcheck-hold-caster`, `m4-playcheck-stow-held` |
| M7, the panels, the looks and the physics | `g4-chat-indicator`, `g4-chat-strings`, `g4-indicators-link`, `g4-panel-page`, `g4-radar-class`, `g6-character-info-strings`, `g6-logout-string`, `g6-options-page`, `g7-hotkeys-unbound`, `g7-tools-hotkey`, `g7-tools-layout`, `m3-combat-default-mode-missing`, `m4-container-window-missing`, `m4-container-window-title-missing`, `m5-8-pack-open-state`; `q7-clothing-palettes`, `q7-item-palette-base`, `q7-weenie-shades`; `m5-creature-held-back`, `m5-godot-body-position`, `m5-object-description-flags` |
| LAN later | `m5-object-pk-status` |
| guards with no work (a loud refusal of a configuration that never runs; they stay) | `m2-throwaway`, `g6-logincheck`, `g6-logincheck-sink`, `m4-journey-catalog`, `panel-layout-dump`, `video-camera` (a recording aid's note), `m4-vendor-food-unsellable` (the comment explains the refusal), `ground-plan-gap` (`GroundCatalog`'s load refusal, M5 item 3) |

**New in item 0:** the TODO names the doc notes introduce, each with its placement (item 0 when closed in item 0, else the item the note names; default item 3 for grounds, item 4 for travel, item 5 for quests, item 6 for death and the autopilot, item 1 for spells and credits, item 2 for gear). Three rows are re-placed, marked below. 48 new names and 3 re-placed.

- **Closed in item 0** (the slice or fix that closed it): `m6-academy-token-kill`, `m6-academy-spawns`, `m6-academy-npc-names`, `m6-academy-leather-wcids`, `m6-academy-xp`, `m6-academy-hive-orb` and `m6-academy-sentry-reply` (a3b); `m6-walk-cancel-seconds` (a5); `m6-trip-way-home` and `m6-ladder-mana-line-book` (F2); `m6-death-outdoor-corpse-walk` (F2); `m6-death-outdoor-kit` and `m6-trip-way-back` (F3); `m6-alloc-flake-fightpicker` and `m6-alloc-flake-indoor-layer` (the Timing tier, F3). 15 names.
- **Item 1 (spells and credits):** `m6-ladder-element-line`, `m6-ladder-buff-profile`, `m6-climber-creation-credits`, `m6-account-formula-plan`, `m6-outskirts-account-formula`, `m6-academy-no-caster`, `m6-academy-war-spell`. 7 names.
- **Item 2 (gear):** `m6-pathwarden-robe-covers-feet`, `m6-pathwarden-item-names`, `m6-foci-missing`. 3 names.
- **Item 3 (grounds):** `m6-outskirts-profile`, `m6-outdoor-height`, `m6-outdoor-line`, `m6-outdoor-band-level`. 4 names.
- **Item 4 (travel):** `m6-ladder-routes`, `m6-academy-courtyard-arrival`, `m6-academy-hive-layout`. 3 names.
- **Item 5 (quests):** `m6-quest-stamp-time`, `m6-quest-step-hunt-until`, `m6-quest-step-kill`, `m6-quest-step-buy`, `m6-quest-step-recall`, `m6-quest-step-confirm`, `m6-quest-step-wear`, `m6-pathwarden-use-range`, `m6-pathwarden-talk-reply`, `m6-pathwarden-chest-open-check`, `m6-pathwarden-timers-save`, `m6-academy-sentry-percent`, `m6-academy-sentry-gift`, `m6-academy-skip`. 14 names.
- **Item 8 (the Atlan chain):** `m6-quest-step-combine` and `m6-quest-step-apply`. 2 names. Closing verdict (F-0446 of the finalization list): both kinds have an act, `QuestStation.RecipeStep` over `QuestCombineChain`, pinned by `QuestStationTests` (the Apply rows with a fail reply and a counted fail item) and `QuestCatalogSqlTests`; the tag text stays only as the loud stop for a kind with no act. The live forge of the wand is not cited here; the finalization list holds it.
- **Re-placed:** `m5-offline-walkcheck-rate` and `offline-walkcheck-flake` move from item 0 (the slice t row above) to item 4: they are Godot smoke-step flakes (the offline player checks), not xunit tests, so the Timing tier cannot hold them; the fix is in the smoke script and the movement seam. `m4-headless-digest` stays with item 0: the lead runs `HeadlessLoopbackTests` three times at the gate. 3 names.
- **Added after the review (doc pass 2: the lead's fix commits and the notes F4 to F8), 13 names:**
  - **Item 4 (travel):** `m6-probe-start-surface` (the skip's leather pickups, live round 8), `m6-academy-sentry-ramp` and `m6-academy-hive-ramp` (the Sentry's and the hive's rooms; they replace `m6-academy-hive-layout` as F6 wrote), `m6-academy-outer-courtyard` (F6 closed its landing and no code carries the tag now; item 4 keeps the Senior Guard's gate as a live check, and the lead confirms or closes it), `m6-academy-ground-probe` (round 4's standing spot). 5 names.
  - **Item 1 (spells and credits):** `m6-climber-strength` (each Strength rank is 150 of capacity; the credit plan decides it). 1 name.
  - **Item 2 (gear):** `m6-starter-burden` (the starter items' sum against the probe), `m6-pathwarden-piece-burden` (a chest piece with no burden read is left). 2 names.
  - **Item 3 (grounds):** `m6-rung-target-margin` (a rung with no `target_margin`), `m6-fight-no-target-margin` (a fight given no margin). 2 names.
  - **Item 6 (Timing-tier candidates):** `CollisionStreamerCorridorTests.The_frame_budget_path_attaches_a_corridor_too` and `AutopilotTests.A_scenario_rebuilt_after_a_hand_back` (the `WornRestorer.Plan` "Collection was modified" failure; that text is not in the repository, so the name is the flake's record). 2 names.
  - **Closed in item 0 (F5):** `m6-climber-no-grant` (the refusal stands; `--allow-climber-grant` is the named opt-in, and item 8's grant is D34's). 1 name.
  - **Closed after the review (code):** `m6-academy-courtyard-arrival` (its row above, by F6's landing checks), and `m6-academy-hive-layout` (replaced by the two ramp names; no code carries it).

**New in item 1:** the names the item's doc notes close, re-place or introduce, each with the item it is placed on (the same form as item 0's block). Closed in item 1 (slice: one-phrase evidence): `m6-ladder-element-line` (a: `SpellPlan.BoltLine` and `BoltLineNames`); `m6-climber-creation-credits` (b: `SkillCreditPlan` and `LevelUpSpend` train the order at each level-up, its tag text kept until the two tests that assert it are retired); `m6-climber-strength` (b: the Strength floor, `war-mage.json` unchanged); `m5-batch-figures` and `m5-leave-refresh-bound` (g: the long run's measures in the constants); `m6-buff-recovery-batch` (g: the recovery stagger; the batch's length is `m6-buff-batch-split`); `m6-account-formula-plan` and `m6-outskirts-account-formula` (g: `AccountFormula`, `LevelFloor.ShortOf`, `ComponentFloor`); `f10-debuff-levels` (f: `DebuffRows.FromSpellTable` and `LowerLevelEffects`, I to VII scored); `f10-picker-data` (f: one appraisal per class gives the maximum health; the name stays for a class answered with no health); `m5-war-pick-data` (f: every element's bolt rows I to VIII); `f11-unknown-kind`, `f10-debuff-gesture` and `opener-unknown-line` (f: the rule per kind, the measured seconds, the arena line check); `f10-stamina-drain-row` (h1, after f: `TryStaminaDrain` reads the picker's rows, proved at `--fight-max-level 4`; the m5-plan row now names only `f10-stamina-drain-line`); `m5-learn-spell-data` (c: `SpellOf` falls back to the catalog, pinned against the dats); `m5-learn-vendor` (c: a profile line's vendor is checked at load; the TODO stays as a guard); `m6-carried-scarab-restock` (d: the buy-trip station, `BuyTripTests`; `BuyTripLiveTests` is the lead's to run); `m5-platinum-stock` is RE-NAMED, not closed (fix slice, 1-R4, D44): the carried-scarab stop stays a named stop, `TODO(m6-buy-trip-autopilot)`, until a plan calls the station with item 4's hop; its remaining texts in the startup audit and the `FightScenario` comment carry the new tag, and `GearKit.cs`'s (item 2's) is for the lead; `m6-vii-loot-rule` (e: a VII Flame Bolt is kept at war ranks 0, 56 and 400). Partly closed: `m6-scroll-read` (e: the learn half, `ScrivenerLearnTests`; the bought half stays open at `ResupplyStation.cs:1276`, item 2). Still open under their reasons in sections 66-72: `m5-logistics-xptable`, `m5-mage-level-credits`, `m5-scrivener-distance`, and `m5-hero-ring-diamond` (not touched; left for the lead to close or re-place).

Re-placed (22 names; f's section 4 rows and a's `ground-plan-family`): item 3 takes 17 (`f10-incoming-per-attacker`, `f11-baseline`, `m5-war-pick-radius`, `m5-ring-seed`, `m5-ring-pull`, `m4-ring-target-not-acquired`, `m5-drain-magic-defence-formula`, `m5-drain-target-stats`, `m5-drain-resistance-mods`, `m5-drain-cast-time`, `f16-drain-one-supplies`, `f19-drain-wind-up-seconds`, `f10-stamina-drain-line`, `fight-target-radius`, `m3-buff-transfer-row`, `m3-stamina-regen-rate`, `ground-plan-family`); item 6 takes 3 (`f23-guard-nothing-paid`, `f23-refresh-abort`, `combat-mode-guard-problem`); item 11 takes 2 (`moveto-parented-target`, `m5-level-floor-check-cost`).

New TODO names (14, each placed): `m6-bolt-line-vii` and `m6-fight-element-line` (a: M7, or item 3 if its first non-fire ground needs a non-fire line); `m6-credit-plan-dats` and `m6-strength-burden-unread` (b: item 1, open at its end, both loud); `m6-scrivener-town-network` and `m6-buy-trip-town-network` (c and d: item 4, D40); `m6-buy-trip-notes` (d: item 4 or later); `m6-buy-trip-seller` (d: a guard, unreachable for the Pyreal and Platinum Scarabs); `m6-held-scroll-trip` (e: item 4); `m6-debuff-line-vii` (e: item 4 or later); `m6-foci-augmentation` (g: M7); `m6-buff-batch-split` (g: the owner's decision, not in an item); `m6-account-formula-start-foci` (h1: item 2); `m6-account-formula-callers` (g: closed for every floor's caller by h1, h2 and w; item 2 holds the one left, `GearKit.CastBurns`; the fix slice (1-R9) closed `BuildStations` (now the login) and reworded `ComponentFloor.cs:14`).

**Fix slice (the review's 1-R1 to 1-R13):** closed or narrowed: 1-R1 (the learn hold carries its cause: `LogisticsStation.LearnHoldCause`), 1-R2's `PlanHeldScrolls` half (side packs scanned; the sale half is the lead's after item 2's merge), 1-R3 (`ScrollKeepRule` keeps only the plan's next level and a VII; `ScrivenerLearnPlan.Need` is Known only on the target itself), 1-R6 (`FightScenario.LeaveBoundFor`), 1-R9 (`AccountNameFor` null without a login; `BuildVerifyStation` takes the login; `TODO(j4-kit-account)` narrowed to a host that gave none), 1-R11 (`AutopilotCheckpoint` persists `ScrollsBought`, `Learned`, `Trained`), 1-R13 (`BuyTripStation.NoTeleportBudget` and `TownLandblocks`). New: `m6-buy-trip-autopilot` (1-R4, D44: item 4's hop, the autopilot's call to the station). Left: 1-R12 (`Identify` returns a handle by contract, `ActionApi.cs:1941`; a refused ask is completed and named once by the existing path, `FightScenarioTests.Band`).

**Timing-tier flake candidates (item 6):** `SoakLineTests.The_tallies_read_n_a...` (a's note: one allocation flake at 4,024 B, passed alone three times in three) and `A_decision_allocates_nothing` (named in the doc brief; no slice note records a failure). Both belong to the Timing tier's retry rule (M4 D8).

**New in item 1's live window (the lead, 2026-11-02 to 2026-11-03):** `m6-walk-goal-tile` (a leg plans only over the tiles round its start, so a walk from Fort Tethana's lifestone to a shop two landblocks away fails `no path: no-tile`; L2 stands the scrivener loopback at the Grand Master of War instead: item 4); `m6-npc-in-door-lane` (climb 3: the walks to Holtburg's Life and Creature apprentices pass the pre-check and stall live 5.5 m before the front door 0x7A9B3005, the Scrivener of Item Magic 0x7A9B301B's body in the door's lane; the fixed world has no NPC bodies or doors: item 4); `m6-holtburg-upper-floor` (the Life and Creature II-and-up scriveners on the upper floor have no walk, `HoltburgScrivenerWalkDatTests`: item 4); `m6-kit-account-formula` (`GearKit`'s kit list stays on the foci formula: item 3); `m6-sale-keep-scroll-restart` (a scroll the loot step kept is sold after a restart: item 6). Climb 2's working name `m6-holtburg-scrivener-rooms` is closed by L4 (the catalog's stops) and never landed in a file. Timing-tier candidates seen in the live window (item 6): `J4JourneyHostTests.The_mages_journey_over_the_stand_in_session...` (once in a group run) and `PathPlannerTests.A_one_kilometre_plan...` (once under load).

**Item 2 (Dressed by rule):** 45 rows: 22 closed, 14 re-placed, 9 new. The 45 are the 29 names of the "Gear, loot and logistics" row, the 7 item-2 names this table did not list (the gear names of the "New in item 0" block, `m4-vendor-old-pwd`, `m6-atlan-mana-recharge`), and the 9 TODO names the doc notes introduce. The review's nits 2-R7 to 2-R14 are placed below and are not counted. A row with a remainder counts as closed, and the remainder is named.

- **Closed in item 2** (the slice that closed it): `m5-self-equip-element` (a: the rung's element first; the fight's call at `FightScenario.cs` 4221 is item 6's); `m5-self-equip-wield-type` (a: types 3-6; types 9 and up stay loud, M7); `m5-keep-aside-spell-name` (a: the dat test over every profile's names; the runtime guard stays in the fight's file, item 6's); `m5-no-caster` (b: the loud `no-caster` stop; the audit's stop is e's); `m5-stone-short` (c: the charge want, bought by b's floor); `m4-gear-mana-reactivate` (c: the mage half, the re-wield after a recharge; the fighters' line stays M4's); `m6-atlan-mana-recharge` (c: the rule and the Atlan test; the wiring is b's; the wand's own rate is item 8's); `m6-pathwarden-piece-burden` (d: code; the live read waits for a chest round); `m6-pathwarden-item-names` (d: the SQL names, PropertyString 1).
- **Closed with evidence** (map.md section 7's close rows, each with its evidence): `m4-caster-value` (`GearKit.cs` 509, `SupplyWeenieSqlTests`, the appraisal's Value); `m5-self-equip-death-rewear` (`WornRestorer.cs` 15, `DeathHandler.cs` 1599, `WornRestorerTests.cs` 14); `m5-self-equip-skill-formula` (loud by design; `QualitiesSkills.Formula` 75); `m5-loot-value-unknown` (the appraisal's Value, `PropertyInt.cs` 35-36; the loud fallback stays); `m4-pickup-merge` (`ItemMoveTrackers.cs` 176, tests 333 and 347); `m4-loot-merge-stacks` (closed in M5 7; the residual is a counter); `m5-resupply-kept-list` (closed in M5 3 c2a); `m5-resupply-refusal-text` (`Vendor.cs` 496-500); `m5-note-merge` (D136, the notes tests); `m5-trip-failed-continue` (`AutopilotTripGiveUpTests.cs` 11-32); `m4-vendor-old-pwd` (ACE `GameEventApproachVendor.cs` 56-58 sends -1 always; the old form fails loud, tested); `m6-pathwarden-robe-covers-feet` (the robe's ClothingPriority 98048 is 0x17F00 and the sollerets' 0x10000, `Creature_Equipment.cs` 93-105); `m6-foci-missing` (a named stop, `AutopilotScenario.cs` 1402-1403, not a gap).
- **Re-placed to M7:** `m5-query-item-mana` (the wire verb; the appraisal re-read covers the rule); `m4-vendor-issellable-wire` (the wire; the sale filter offers no class ACE refuses); `m5-loot-buyprice-wire` (the wire; the profile's `buy_price` stands); `m5-dequip-fallback-full` (the reducer; the gear path avoids it); `m4-appraise-fail-live` (a creature appraisal, not gear); `m5-stone-field-refill` (the lead's decision: home trips suffice against the 5.5 h drain); `m5-8-pack-capacity-unknown` (a UI file); `m5-gear-verdict-grant-aware` (`GearScenario.cs`, cosmetic).
- **Re-placed to item 6:** `m5-loot-approach-trace`, `m5-loot-walk-for-los` and `m5-loot-walk-back-walk` (the fight's loot walk; the map offered item 6 or M7, and the climber now loots, so item 6); the runtime half of `m5-keep-aside-spell-name` and `FightScenario.cs` 4221's `ElementOf` call (the fight's file). Not §9 names, so not counted: the DeathHandler's rearm not clearing the out-of-mana flag (the flag clears only on the resupply's wields), and the BuffCycleTests K5 allocation flake (a Timing-tier candidate: 3,344 bytes under load, passed alone).
- **Re-placed to item 8:** `m5-pack-short` and `m5-side-packs-use` (the pack-buying trip is item 8's, `ResupplyStation.cs` 134).
- **Re-placed to item 1:** `m6-starter-burden` (left open for item 1's Strength plan, with a live read in the climb).
- **New in item 2, placed to item 3** (grounds: the ground fields, the profiles' vendors and loot, the purse): `m6-ground-damage-types` (the armour stub until item 3's `m6-ground-fields`); `m6-floor-vendorless-ground` (a ground with no vendor is not floor-audited); `m6-no-robe-vendor` and `m6-no-stone-vendor` (a profile's vendors list no robe or charge); `m6-outskirts-loot` (the outskirts profile has no loot section); `m6-purse-note-count` (a ground that grants no note needs count 0; the outskirts purse is item 3's file).
- **New in item 2, placed to item 2's fix:** `m6-floor-needs-loot` (with loot off the audit's trip is spent; the fix is `LootOn` on the audit, the fix slice's R1; the lead confirms at the merge).
- **New at item 2's live window:** `m6-climber-start-weapon` (item 6: the level up job began with a weapon wielded, not the Training Wand; the bind's tie was refused once and the `NoCasterHeld` recovery wielded the wand); `m6-low-level-trip-cadence` (item 3's outskirts pass: no trip came in 72 minutes at levels 6-9, so a looted upgrade waits unworn and the trip's spend waits; item 1's spend at each level-up covers the experience).
- **New in item 2, placed to M7:** `m6-armour-profile-unread` (an armour appraisal with neither the profile nor the floats); `m6-returns-file` (a malformed `returns` block fails with this name).
- **The review's nits** (2-R7 to 2-R14; not §9 rows):
  - 2-R7 (the outskirts `sources.vendors` text is stale): item 3, the outskirts profile.
  - 2-R8 (two copies of the element rule, `ResupplyStation.Gear.cs` `Judge` and `WornRestorer.ElementFor`): item 6, the trip's gear path; no behaviour change.
  - 2-R9 (unnamed tolerances in `ReturnNpc` and `ReturnPass`): item 5, the Pathwarden return (`m6-pathwarden-use-range`).
  - 2-R10 (`CasterManaRule.ChargeMana` cites no SQL rows; the Atlan rate is the spec's): M7, item 8 reads the wand.
  - 2-R11 (`GearContext.CarriedBurden` is never set): item 1, the climber's load (`m6-climber-strength`).
  - 2-R12 (the floor's purse ignores the loot the trip sells): item 6, the audit's stop before the sale.
  - 2-R13 (UNCERTAIN: Ecutha buys on the outskirts before her stop point is walked): item 3, the outskirts profile; the review's fix is her mask 0 until a live walk.
  - 2-R14 (the floor-caster keep applies to every character that loots): M7; the gate's fighters loot off.

**New in item 4:** the names this item's doc notes close, narrow, re-place or introduce (the same form as items 1 and 2). The slices were T1 to T4b, W1 to W6b, F1 and F2; the review's findings 4-R1 to 4-R11 are fixed in F1 and F2 (named in the lines below where they close a name). The live rounds are in section 8's item 4 record; the next block adds the names of the re-draft, the live rounds and F3-F6.

- **Closed in item 4 (slice: one-phrase evidence):** `m6-walk-goal-tile` (W1: the horizon toward a room's land point, `GoalTileDatTests`, Zisaha's room three landblocks away); `cross-landblock-rooms` (W1: `IndoorOutdoorPathSource(planner, goalCells, startCells)`, Holtburg's healer to the Life apprentice's stop); `m6-npc-in-door-lane` (W2: `NpcBodyFeed`, `NpcBodyTests`, the Scrivener's body walked round in `HoltburgScrivenerWalkDatTests`; the live walk is the lead's window); `m6-front-wall` (W6a rule 6 and T3a: the hop's approach fallback, `RungChangeTests`; the live Network rooms are the lead's round); `m6-island-run-burrow`, `m6-island-run-lodge`, `m6-island-run-cave`, `m6-island-run-quarters` (W5: the 4 m runs from the Refuge and the hub drops arrive with 0 rungs); `nav-water-corner` (W3 and W5: the sea wall and partly flooded landblocks, 14 island runs planned and confirmed); `m6-gem-in-travel-file` (T3a: `TravelGem`, `TravelRoutesSqlTests`); `m6-way-home` for the hubs as starting places (T3a: the Network's and the Facility Hub's ways, `RungChangeTests`); `m6-tie-memory` (T3b, for the autopilot: `ReadTieMemory`, `AutopilotRungTravelTests`); `m6-first-tie-walk`'s travel half for routed grounds (T3b and F1 4-R1: the autopilot and the journey's travel go by the rung change, `A_trip_started_in_a_routed_ground_at_11_without_lifestone_recall_goes_home_and_back_by_the_rung_change`); `m6-buy-trip-autopilot` (T4b: `AutopilotBuyTripRule`, `AutopilotBuyTripTests`); `m6-buy-trip-town-network` and `m6-scrivener-town-network` (T4a: `TownNetworkTrip`, `ResupplyRun.TownLearnTrip`, `BuyTripStation` by the hop, `TownNetworkTripDatTests`); `m6-academy-hive-ramp` for the room graph (W4: the hive's deepest room reaches 144 cells; the body run from 0x100 is open, the lead's call); `m6-cave-doorway-0113-0114` and `m6-burrow-walk` (item 3's rows: closed on W4's evidence; their re-draft and un-skip are slice R, after item 3 merges); `m6-tethana-grand-masters` (W6a: the gate's passage (rule 1) and the stop (107.3, 84.9, 220) confirmed, reached by the runner's room refusal step, `GoalTileDatTests`; the remainder is named under the re-placed and new names); `m6-holtburg-upper-floor`'s room half (W6b: Holtburg's inner stair walked and climbed; the lane half is W6a's).
- **Narrowed:** `m6-holtburg-upper-floor` (F2: the plan now reads whole to the upper floor and does not confirm at the 0x100 to 0x103 doorway step, `HoltburgScrivenerWalkDatTests.The_upper_floor_scriveners_plan_in_by_the_front_door_and_up_the_stair_and_keep_one_doorway_gap`; the fix is a catalog stop or the confirmer's floor probe at that approach, item 4's follow-up or M7); `nav-static-footprint` (W5: the tilted physics half is closed; the small statics and the yaw-only parts stay open, placed to item 4's lead for the wayfinder's feel); `m5-8-approach-obstacles` (W6a: the fight walks and the wayfind legs have the body feed; the route-play walkers stay without it, M7); `m5-portal-retie-route` (T2 and T3b: the travel half covered for every routed ground, the den's untied case and the autopilot's wiring stay, M7 for the den); `m6-first-tie-walk` (narrowed to an untied ground no route reaches, the den, with `m5-portal-retie-route`); `m4-travel-no-reason` (T2: every leg of the rung-change station names its failure); `m6-portal-front-facing` (T3a: the front now uses the facing; the live round judges the Network rooms, so it stays open); `m6-way-home` (narrowed to the named stop for a place with no way, `TODO(m6-way-home)`); `m6-academy-sentry-ramp` stays open (the Sentry's shafts 0x860202C4 and C5 are floorless, W4).
- **Re-placed (with why):** `m6-abode-pits` to M7 (W6b: no walk from the arrival past the pit 0x2A9 exists in the dats or the world, a walking body stops at the brink (edge slide), and the far half needs a jump leg, new movement: the runner's jump, the confirmer's flight check, the Jump skill and ACE's fall damage as a named rule; the lead may place it in a later item-4 slice if the Abode rung must be live in M6; the pit's log stub is F2's); `m6-monyra-stop-point` and `m6-ecutha-stop-point` (re-checked, not closed: both stops are inside rooms, where NPC bodies are not on the plan; the lead's live window of item 4, else M7); `m5-lifestone-point-other-towns` to M7 (T4a: the trips come home by the recall or by portals to Holtburg, so no other town's lifestone point is read; its code site stays); `m6-ladder-routes` to item 3 (the data is right; `war-mage.json` relabels the Temple 20-40 to `walk:new-colier`); `m6-island-water-run` closable on W3 and W5 (the Holding is a walk: 2,870 m from the Refuge, 1,551 m from the Barracks drop, about 830 m of wading) with its edits (`Ladder.cs:122`, `war-mage.json:395`) item 3's; `m6-island-vendors` stays open for the travel question (the island's Mage sells scarabs up to Silver only; home stays Holtburg, D48).
- **New TODO names (each placed):** `m6-ground-route` (T1: the named stop in `TravelRoutes.FirstAdmitted`, consumed by the rung change and the autopilot's rule, item 4; it stays for a ground with no route); `m6-way-home` (T2: the named stop for a place with no way, item 4); `m6-rung-leg-kind` (T2: a loud stub for a leg kind with no runner; none today; item 4 or later); `m6-network-direct` (T3a: from the Network the out route goes home first, two extra hops, correct not short; item 4, the live round judges); `m6-front-wall` (T3a, closed by W6a, above); `m6-npc-indoor-bodies` (W2: an NPC body in a room is not on the plan; item 4's later slices or M7); `door-lever` (W6a and T4a: a door opened only by its linked lever, Fort Tethana's gate; its Use-the-lever walk is item 4's later slice or M7; it blocks the Grand Masters behind the gate, Stonehold's VI trips and a Fort Tethana home's Network trips); `lane-side-stairs` (W6a: a door above the ground whose stair turns aside gets no lane, e.g. the Refuge's six doors; closed by M6 7 A, see the item 7 block); `m6-town-scrivener-stops` (T4a: the Dryreach and Stonehold stops, item 3's `scriveners.json`); `m6-neydisa-walk` (T4a: Philomon's walk from Neydisa's drop finds no path; M7 unless a live window needs it); `m6-holding-tie-first-visit` (D51, closed as impossible, above); `m6-abode-pits` (W4, W6b: re-placed to M7, above); `m6-tethana-grand-masters`'s remainder (the other two Grand Masters, 0x72581032 and 0x72581035: item 3's stop and the lever, `door-lever`).
- **The review's fixes** (F1, F2; not §9 rows): 4-R1 the journey's travel and the death's corpse trip ask the rung change (F1); 4-R2 the one tie slot (F1); 4-R3 the way home from the ground that holds the body (F1); 4-R4 the buy-trip call asks the station's own town choice (F1); 4-R5 the pit logs its stub (F2); 4-R6 the gem replaces the hops into the island after a named failure (F2); 4-R7 the Trip state's progress note (F1, by reasoning, not a rig measure); 4-R8 a lever-only way home is refused by name (F1); 4-R10 the stale texts (F1, F2); 4-R11 the places carry their sources (F2). Both later closed by R2: the den's landed recall and tie use the one slot (`SetPrimaryPortalTie`), and `CellRoutePlanner.PitLog` is bound to the session log at both hosts' start.

**Added in item 4 after its doc pass (the re-draft, the live rounds and the fixes F3-F6; the lead):**
- **Closed:** `m6-cave-rung-swap`, `m6-cave-doorway-0113-0114`, `m6-burrow-walk`, `m6-ladder-routes` (`walk:new-colier`), `m6-island-water-run` (R1); `m6-npc-in-door-lane`'s scriveners texts, `m6-tethana-grand-masters` (the stop) (R2); `m6-front-wall` (W6a, live: F3's room front and F5's approach side); the island runs' `m6-island-run-*` (W5).
- **Item 6 (death and the autopilot):** the retreat on a run leg, the corpse run after a leg death, vitae on the island (F6 "For item 6"); a `died:` failure is followed by the journey's recovery (`JourneyScenario.EndStation`); `m6-fight-back-war-spell` (the run leg's fight-back casts the war bolt only; one helper with `AcademyRun`'s).
- **Item 7 (gate A and its fixes):** `m6-island-run-live` (DoD 5's island leg live: rounds 4 and 5, `cache/m6/4/live/r4-*` and `r5-*`: the level-11 run to the Burrow and the level-61 run to the Holding died to island creatures; the hops proven live); `m6-loopback-burrow-kit` (closed in item 5: F3 and F4, the stock-only plan); `m6-quest-loopbacks-wield` (item 5's round 3: the loopbacks' journeys start at the bind with the Wand in the pack, not wielded; wield the pack's caster before the bind's tie, then `KillTaskLiveTests` and both `TrophyLiveTests` cases: DoD 7 and 8's live proofs); `m6-gate-den-storey-race` (the den fight's walk to the lower floor cut by attackers past 300 s: item 4's round 3 with 16 cancellations, item 3's master gate passing with 11, round 4 passing); `m6-gate-respawn-lifestone-race` (the scripted death's "no lifestone within 15 m" read 5 ms after the arrival: round 3, and item 3's master run's re-measure); `m6-gate-mage-spent-xp` (round 4's journey-mage judge "spent_xp 0 under 1" at the logistics station) and `m6-gate-autopilot-cycles` (round 4's autopilot-mage cycles=1 of 2 with deaths=4); `m6-dungeon-run-share` (the Burrow, Lodge, Quarters, Abode and Holding legs walked over the bound, R1); `m6-town-scrivener-stops` (Stonehold's Creature Grand Master 0x764D503E: no stop whose ring stands, R2). Item 6's round 2 added `m6-lowrung-loopback-book` (`LowRungDeathLiveTests` case (a): the Throwaway learns the den's 24-line book at level 6, which its mana cannot carry; teach the plan's book at the level, then run the case) and `m6-mana-dance-net-yield` (BuffCycle: a low-level Stamina to Mana nets less mana than it costs; judge the yield before the press).
- **Item 10 (gates B and C):** `m6-cave-ground-probe-021E`, `m6-cavern-ground-probe-0209`, `m6-habitat-ground-probe-011A` (two or three tour legs refused "no walkable ground", R1).
- **Item 11 (the Holding):** `m6-abode-pits` (the jump leg: the far half of the Abode and the Holding; the Holding hunts 54 of 184 slots on foot); `m6-holding-run-slaves` (round 5: a level-80 Tusker Slave on the 2.8 km run from the Refuge; the climber's first trip at 75, D30).
- **M7:** `m6-neydisa-network-front`, `m6-neydisa-walk` (F3, T4a: walks no stop needs), `door-lever` (Fort Tethana's gate), `m6-npc-indoor-bodies`. (`m6-facility-hub-rooms`, `m6-network-qalabar-step` and `lane-side-stairs` were M7 here and are closed in item 7.)

**New in item 5:** the names this item's doc notes close, re-place or introduce, each with its placement (the form of items 1 to 4). Item 5 is the quest runner's and the tusks' item: the loader and its six kinds (Q1), the timers (Q2), the station and its shared runner (Q3, Q4), the quest files (Q6a), the autopilot's tusk errand and the headless answer (Q5), the Cave of Alabree and its travel data (Q6b), the walks (W, W2) and the review's fixes (F1, F2). The live rounds are section 8's item 5 record. Where a doc note names no item for a new name, the doc pass places it and the lead confirms (marked "doc pass").

- **Closed in item 5** (14 rows; the evidence, with the live proof in section 8's record where a round is named): `m6-quest-step-kill` (Q3's kill step in `QuestRun`; `KillTaskTests`; live `KillTaskLiveTests`); `m6-quest-step-hunt-until` (Q3 and Q4: `QuestStationTests`' held-count and fight-argument tests; live `TrophyLiveTests` (b)); `m6-quest-step-buy` (Q3: `QuestRun.BuyStep` over `CheckedBuy.Judge`; the judge has no test of its own, the buy-trip's rig covers the same checks, and no live buy ran in item 5); `m6-quest-step-recall` (Q3: `QuestRecallLeg`, the rung change's recall legs; no rig test, no live run); `m6-quest-step-confirm` (Q1 and Q3: `QuestConfirmRuleTests`, `QuestStationTests`' confirm test); `m6-quest-step-wear` (Q3: the shared Wear, proved by `AcademyChestLiveTests` in item 0); `m5-6-headless-confirm-reply` (Q1's rule, Q3's confirm step, Q5's tick and `ServerConfirmation.OnClosed`: `AutopilotConfirmTests`, `ServerConfirmationAutomationTests`); `m6-pathwarden-timers-save` (Q2: `JourneyContext.CompleteQuest` through `PathwardenRun`; `QuestTimersStoreTests`); `m6-pathwarden-use-range` (item 0's round 9 read the chest at 1.5 m; the return pass's tolerances are named `ReturnWalkSlack`, `ReturnGiveSlack` and `ReturnNpcMatchRadius`, review 2-R9); `m6-pathwarden-talk-reply` (no talk step in `pathwarden.json`; nothing to test; the tag dropped); `m6-pathwarden-chest-open-check` (item 0's round 9: the chest opened, 3 of 4 pieces worn); `m6-academy-sentry-gift` (one SELECT, weenie_properties_string type 1 of object 49563: Facility Hub Portal Gem); `m6-academy-skip` (`academy-skip.json`, D37, round 9); `m6-loopback-burrow-kit` (item 4's, closed by F3 and F4: `KitPlan.For`'s `stockOnly`, `GearKitTests`).
- **Re-placed** (5 rows, with the decision): `m6-quest-stamp-time` from item 0's item 5 to item 9 (D59); `m5-6-abort-no-unverified` from item 5 to M7 (D59); `m6-hills-citadel` and `m6-fight-element-line` from item 3's "M7 or the owner" to item 10 (D53); `lane-side-stairs` from M7 to item 7 as `m6-brighteyes-walk` (D62). The review's profiles move with DoD 8: the Eater Jaws, the Lost Pet and the Faces of the Mukkir (Expert) profiles, and DoD 8's "one of the four others on a built character", to item 9 (review 5-R9; not section 9 rows).
- **New TODO names** (18, each placed): `m6-quest-loopbacks-wield` (round 3: wield the pack's caster before the loopbacks' bind; item 7, the live proofs of DoD 7 and 8); `m6-quest-timers-no-store` (Q2: the host keeps no file, the plain headless journey and the loopbacks; item 9, with whoever wants the timers across runs); `m6-quest-timers-unreadable` (Q2: a loud stop naming the file and the JSON path; no placement, the owner moves the file aside); `m6-quest-timers-save-failed` (Q2: a loud stop; no placement); `m6-quest-pick-up-container` (Q3: a pick-up from a container that is not a creature; item 8, or when a quest needs it); `m6-fight-spec-argument` (Q4: a malformed `den-fight` argument; a loud stop; no placement); `m6-confirm-unclosed` (Q5: an answered question still open 5 s later, a warning and no retry; item 5's gate, report-only, M7 if never seen); `m6-brighteyes-walk` (F1, W2: the Refuge's six doors, `lane-side-stairs`; item 7, D62); `m6-ramp-step-down` (W, W2: the physics' ground probe on the Alabree ramp; item 9, D62, a physics change in Lifestone.Data); `m6-alabree-entry-walk` (Q6b, W: the Holtburg to Alabree entry walk; item 9, D62); `m6-alabree-way-home` (Q6b, W: the Surface exit's run home, 387.2 m; item 9, D60 and D62); `m6-alabree-run-through` (Q6b: the dungeon's legs blocked at 0x01BE and 0x01F3; item 9, with the climber's kill-task call; doc pass); `m6-lin-shoichi-walk` (Q6b, Q6a: Shoichi's street door sill 1.2 m over the room's floor, the room graph's pit rule; item 9, with the Tusker Guard task (D54); doc pass); `m6-alabree-element` (Q6b: fire halves the damage on the Alabree mobs; item 9; doc pass); `m6-alabree-young` (Q6b: the young are targets, not counted by the Kill Task; item 9; doc pass); `m6-alabree-supplies` (Q6b: the Cave's kit and stock are the Lodge's; item 9; doc pass); the draft's linkable generator 0x70162016 (Q6b: dropped then; closed by M7 maps: a linked creature that is also a generator is a slot); `m6-tusk-unprofiled-grounds` (Q6a: the five tusks with no profile; item 10, D57).
- **Counts:** 18 new names (3 with no placement, the loud stops: `m6-quest-timers-unreadable`, `m6-quest-timers-save-failed`, `m6-fight-spec-argument`), 14 closed, 5 re-placed, and the review's 5-R9 profiles moved to item 9.

**New in item 6:** the names this item's doc notes close, narrow, re-place or introduce, each with its placement (the form of items 1 to 5). Item 6 is death on the ladder (the drop rule, the corpse off the ground, the journey's death station, the heal's components), the retreat, the fight's walk seam and its users, the station's fight-back, the job menu and the run-time task, the audit's acts, the trip mean and the restart, and the connection. Evidence is the code and the test named; the live rounds are section 8's item 6 record.

- **Closed in item 6** (48 rows, the evidence in brackets):
  - the fight's walk (B1, B2): `m5-defend-walk-to` (`FightScenario.StartDefenceWalk`, `FightScenarioTests.WalkTo`); `m5-loot-walk-for-los` (`LootLosSpot`, the stage `LosWalk`, `FightScenarioTests.WalkTo`); `m5-defend-loot-first` (the loot step's aggro rule over Seek, Looting and Wearing, `FightScenarioTests.WalkTo`); `m5-loot-approach-trace`, `m5-loot-walk-back-walk` and `m5-defend-step-spots` (the three on `OutdoorFightWalk` and the headless `GroundFightWalk`, `FightWalkSeamTests`; the tag `m5-stuck-spot-patch` leaves the code with them).
  - the death (C1, C2, D): `m6-gate-respawn-lifestone-race` (`DeathScenario`'s re-reads, `DeathScenarioTests.RespawnRace`); `m4-death-start-at` (`DeathScenario.StartAtProblem`, `J2bDeathSeamTests`); map-death section 2's gap (a), 0x04A3 re-decides (`DeathHandlerTests.M6_6_C1_an_untied_refusal_*`); gap (c), nothing dropped (`DeathDropRule`, the drop-rule theory of 12 rows); gap (b), the corpse off the ground (`route=leg`, `RungRouteStopAtTests` (16), `DeathHandlerTests.M6_6_C2_*`); section 1's journey gap, a `died:` station (`J1JourneyDeathStationTests`, 3); the KeptWalk row (`DeathHandlerTests.M6_6_C1_the_corpse_trips_fight_keeps_the_whole_walk_seam_of_the_ground_walk`).
  - the station and the guard (I): `m5-station-defend` (`HarmHealRun.FightBack`, `P7pHarmHealPreCheckTests.M6_6_I_*`); `combat-mode-guard-problem` (`CombatModeGuard.Describe` exhaustive, `CombatModeGuardTests.M6_6_I_describe_is_exhaustive_*`).
  - the retreat (E, F1, F2): `m5-fight-death-midrun` (`RetreatRule`, `RetreatRuleTests` (12), the wiring `AutopilotRetreatTests` (6)); `f23-guard-nothing-paid` (`AutopilotVitalsGuard.NothingPaid`, `AutopilotRetreatTests`); `m5-autopilot-reason` (every asked reason has its arm; the default is the named stop `failed:fight:unrouted-reason:<name>`); `m6-fight-back-war-spell` (the pick, `WarBoltPick` with `WarBoltPickTests`; the no-war-spell stop as a rule, R1F's `WarBoltPickTests.A_refused_bolt_is_dropped_...`).
  - the trip and the restart (ME, F3): `m5-autopilot-stop-recall` (`FinalRungTry`, `AutopilotStopRecallTests`); `m6-trip-mean-empty` (`NoteTripLength`, `AutopilotD126Tests`); `m6-trip-mean-resume` (`AutopilotSeed` and `AutopilotCheckpoint` fields, `AutopilotResumeTests`); `m6-resume-loot-queue` (`FightScenario.KillCorpses` and `SeedLoot`, `FightScenarioTests.F3`, `AutopilotResumeTests`); F2's open point, the retreats total in the checkpoint (`CheckpointTally.Retreats`).
  - the gear and the audit (MG, MF): `m6-kit-account-gap-text` and `m6-kit-account-formula` (`GearKitTests`; the two Client callers pass `AccountFormula.HoldsFocus`; the legs stay on the foci formula, named in `GearKit`'s parameter); `m6-sale-keep-scroll-restart` (`ScrollKeepRule.Hook` in `IsKeptAside`, `M6_6_MG_*`); the review's 2-R8 (`ResupplyRun.Judge` calls `WornRestorer.ElementFor`, `M6_6_MG_the_gear_judge_*`); `m6-climber-start-weapon` (the audit's caster check before the bind, `AutopilotAuditActsTests`); `m6-chat-controls-robust` (the audit's settle cancels the queued actions, `AutopilotAuditActsTests`; the chat half is MD1's); `m5-audit-kit-unread` (one re-ask, then `named unread`, `AutopilotAuditActsTests`); the review's 2-R12 (the stop waits for the sale, `AutopilotAuditActsTests`); the full audit's judge without `DamageTypesOf` (`FullAudit.cs`, the `CasterPick`, build-checked).
  - the controls and the connection (MD1, MH): `m5-autopilot-chat-missing` (`AutopilotHost.WireShell` tests `Chat.Main`); `m5-autopilot-test-chat` (`ChatWait`, 60 s, `AutopilotHostTests.Controls.cs` (3)); `m4-autobuff-key-unwired` (D66); `m5-8-orphaned-login` (the probe, the one re-login and the stop, `AutopilotOrphanTests`; the race itself cannot be staged offline); `m5-autopilot-ui-reconnect` (`PlayChecks.Reconnect.cs`, seven rows).
  - the live round 1's fixes (R1F, R1G): the bind's tie without Lifestone Recall (`J3bStationTests`); the fight-back's component refusals (`RungChangeTests`, `WarBoltPickTests`, `P7pHarmHealPreCheckTests.M6_6_R1F_*`); the lost combat mode (`RungChangeTests.The_magic_mode_is_checked_before_each_cast_*`); `m6-deathhandler-topup-components` (the top-up heal loop of about 2,250 casts: Heal Self VII dropped for the trip, R1G); `m6-quest-step-bolt-components` (`QuestStepLeg` on `ChooseCastable`).
  - stale rows the maps found closed: `m5-autopilot-death-unscripted` (the autopilot's death tally and the death station's entry, `AutopilotScenario.cs` 185 and 2544, `DeathScenario.cs` 689-704, `JourneyContext.cs` 205, M5 4 a3); `m4-mode-watch` (`DeathLegRunnerTests.cs` 431 asserts its absence); `m5-keep-aside-spell-name`'s static half (every profile's keep-aside checked against the spell table, `KeepAsideRuleTests.cs` 341, M6 2 a); the PathPlanner timing row (`PathPlannerTests.A_one_kilometre_plan`, tiered at `PathPlannerTests.cs` 364 before item 6).
- **Closed as designed** (7 rows, each with its sentence):
  - `m5-autopilot-fight-stop`: "only `FightScenario` implements `IStoppableFight`; the guard serves a test station" (ME).
  - `m5-station-where-home`: "`StationWhere` names fixed places; a ground's own home is a profile fact (D26), checked by the run against the ground's lifestone landblock" (MG).
  - `m5-audit-corpse-in-view`: "the audit recovers only the corpse its death checkpoint names; a corpse in view with no death in the checkpoint is an earlier death's, and walking to it would be a guess" (MF).
  - `m5-audit-restock`: "the audit makes one trip; what is still short after it is the designed hand-off to the fight's counters" (MF).
  - `m5-autopilot-test-key`: "the drill proves both halves; a keyboard Move Forward binding that the game cannot press fails loud and named (`ControlDrill.cs` 565); a movement-action fallback was refused" (MD1).
  - `m6-task-quest-unknown` (MB): "a quest task whose key is in no quest file stops `failed:quest:<key>:not-in-catalog`; the option parse and `UseTask` already refuse such a key, so it is reached only by a host that skips both."
  - `m6-menu-layout` (MC): "a guard only; it fires in a host without the embedded layouts, logs once and leaves the menu closed."
- **Narrowed or kept open:**
  - `m5-audit-kit-restock` (MF): a caster or a robe in the kit goes through the gear floor (`StartupAudit.FloorRoute`); the gloves, the packs and the foci stay named (`kit_missing=`, report-only). The row stays open for them: placed M7 (doc pass; MF proposed item 6 or later).
  - `m6-quest-loopbacks-wield` (item 5's row): the wield is in `LowRungDeathLiveTests`' stand-in journey (H). `KillTaskLiveTests` and `TrophyLiveTests` still lack it: item 7 copies `WieldStep`.
  - `m4-corpse-run-range` and `m4-valuable-bonded-flag` (map-death's J live reads): open until the lead's round reads them; case (b) of `LowRungDeathLiveTests` logs the arrival and range lines for the first. Placed item 6 (the lead's live read).
  - `m6-first-tie-walk` (item 4's): the death's 0x04A3 re-decides to the rung change (C1); only a ground with no rung change still stops at it.
  - `WornMemory.Shared`: the default stays for the standalone death leg and the callers that pass none (F2's list). Removal is the lead's call.
  - the map-death record-only rows `m5-death-corpse-runner`, `m5-death-rearm-standalone`, `m5-death-tally-resume`, `m5-death-older-corpse` and `m5-wing-death-recovery`: not decided here; close-as-designed or retire is the lead's call.
- **Re-placed:** `m5-attacker-reach` (B2: ACE works the reach out per attack on the server, `Monster_Combat.cs:165-215` at @95ef426d; the client reads neither the creature's spell, skill nor launcher) from item 6 to M7, with `m3-autotarget-attacker-id`, or a profile value per creature (D26). `m5-defend-attacker-unseen` stays blocked on the same M7 name.
- **New TODO names** (9 open; 8 placed, 1 with no placement):
  - `m6-menu-round`: item 9 (D65). The level up row names it in its why.
  - `m6-retreat-rung-drop`: item 10 (D68). A second retreat from one ground in one cycle stops `retreat:again:<ground>`; the ladder's step back.
  - `m6-retreat-fight-aside`: M7 (doc pass). In the fight, the rule's `aside=` is the guard's, since the fight's own emergency drain does not expose its set-aside; needs a default member on `IStoppableFight`.
  - `m6-resume-loot-unfound`: M7 (doc pass). A kill whose corpse the step has not yet found has no guid, so the checkpoint does not carry it.
  - `m6-chat-task-host`: no placement (doc pass). The interface's default body answers a host that has built no tasks; only `DialControls` implements it.
  - `m6-outdoor-floor-spots`: M7 (doc pass). Spots between the profile's outdoor cells; B2's step never needed them.
  - `m6-death-rig-climber-vitals`: item 7 (doc pass; test-only, optional). The death rig's respawn vitals are the scripted level-126 mage's (`ScriptedCaster`); the climber's own maxima need a `ScriptedCaster` change or the dats' formula.
  - `m6-journey-formula-account`: M7 (doc pass). `JourneyContext` carries the account's key, not the login name the server hashes, so the run leg's pack check judges only a pack that holds the War Magic focus (R1F).
  - `m6-gear-station-focus-test`: M7 (doc pass; no behaviour change). The journey's gear station passes `KitHoldsFocus` (always true): its factory gets no session, and its kit lists the four foci itself (`JourneyStations.cs`, MG).
- **Timing-tier moves** (four tests; the default floor falls by four, the lead's baseline file): `SoakLineTests.The_tallies_read_n_a_without_an_autopilot_and_the_autopilots_numbers_with_one` (the 4,024 B allocation flake; A); `CollisionStreamerCorridorTests.The_frame_budget_path_attaches_a_corridor_too` (the 100 ms frame budget; A); `RecoveryRulesTests.A_decision_allocates_nothing`, the untagged copy (A); the `BuffCycleTests` K5 allocation twin, `BuffCycleTests.cs` line 1009 (MH). `J4JourneyHostTests` stays `Exhaustive` (it reads the dats and needs the stand-in session); `AutopilotTests` is not moved (its flake was the `WornMemory.Shared` race, fixed by F2). The Timing tier ran alone at 30 passed (A).
- **Counts:** 48 closed with evidence, 7 closed as designed, 4 timing moves, 9 new open names (8 placed, 1 with no placement), 1 re-placed, and the narrowed or kept names listed above. The slice notes give 186 new default tests (MC's count is not in its notes); the lead's section 8 record carries the total.

**New in item 7:** the names this item's doc notes close, re-place or introduce, each with its placement (the form of item 6's block). Item 7 is gate A and its fixes: the walks (the stairs, the way out, the hub's floors, the statics, the run share), the trip's budget, the climber's health floor, protective lines, dance and rest, the fight's refused casts, finishing bolt and hit wait, the death in a ground and its corpse trip, the route fallback, the recovery and the skills row. Evidence is the code and the test named; the live rounds are section 8's item 7 record. The entry touch, the tiles, the death's way home and the recovery repeats changed code with no row of their own; they are in section 8's record.

- **Closed in item 7** (28 rows; the evidence in brackets):
  - the walks (A, G, J, Q, F, H): `m6-brighteyes-walk` and `lane-side-stairs` (A: `LaneStairs`, `BrighteyesWalkDatTests` with no pins left, `The_walker_climbs_the_turned_stairs_to_Brighteyes_with_no_rung`; H closes the loopback half, `TrophyLiveTests` (a) walks, and round 1c's Trophy (a) passed live); `m6-holtburg-upper-floor` (G: `HoltburgWalkOutDatTests`, every upper-floor scrivener walked in and out); `m6-ecutha-stop-point` (G: `VendorStopConfirmDatTests`, `Gaps` empty); `m6-network-qalabar-step` (G: `TownNetworkWalkDatTests`, all three Known rows reached); `m6-town-scrivener-stops` (E and G: the Stonehold stop, `TownNetworkTripDatTests`, `Stoneholds_drop_reaches_the_Grand_Masters_...`); `m6-facility-hub-rooms` (J, re-placed from M7 by D70: `FacilityHubWalkDatTests`, `TownNetworkWalkDatTests` with its nine pins removed; live round 1d's hub-burrow); `m6-behind-counter-start` (new in G, closed by Q: `HoltburgWalkOutDatTests.RingGaps`, the two rows left); `m6-alabree-run-through` (Q: `AlabreeCaveWalkDatTests`, `The_caves_whole_tour_walks`); `m6-cave-ground-probe-021E`, `m6-cavern-ground-probe-0209` and `m6-habitat-ground-probe-011A` (Q: `IndoorRunThroughDatTests`, `WalkGapTodo` empty, all 13 dungeons pass with no gap skip; the three are item 10's probes, closed here); `m6-dungeon-run-share` (F: `IndoorRunThroughDatTests` on the Burrow, Lodge, Quarters, Abode and Holding, the five `WalkGapTodo` rows gone).
  - the spend and the health (R, X, AD, B, C): the owner's correction, the level-up spend and the health floor (R, no name: `LadderLineTests`' mid-run tests, `ClimberHealthRuleTests`, `XpSpendRuleTests`; live proof owed to the next rehearsal's `xp: health:` lines); `r2b: no protective line in the plan` (X, no name: `ProtectivePlanTests`, `ScrivenerLearnTests` (M6_7_X), `LogisticsCountersTests.Purse`, `BuffCycleTests` (M6_7_X), `HuntingGroundDatTests.A_climbers_low_grounds_carry_the_protective_lines_formula`); `m6-climber-dance-lines` (new in X, closed by AD: `DancePlanTests`, `ManaOrderTests`, `PullRestRuleTests`, `FightPullRestTests`, `ScrivenerLearnTests` (M6_7_AD), `HuntingGroundDatTests.The_stamina_to_mana_base_mana_is_the_spell_tables`); `m6-quest-loopbacks-wield` and `m6-lowrung-loopback-book` (B: `CasterWieldTests`, `ClimberBookTests`; round 1's wield works live; the case (a) itself is `m6-lowrung-loopback-outdoor-fight`, M7); `m6-gate-mage-spent-xp` (C: the `spend_why=` field and the journey judge in `SliceCheckAndSmokeTests`; a zero passes only with `pool-covers-nothing`); `m6-mana-dance-net-yield` (C: `ManaOrder.NetYield`, `ManaOrderTests`).
  - the fight and the cycles (D, K): `m6-gate-den-storey-race` (D: `FightScenarioTests.Crossing.cs`, six tests; the five gates in D's record); `m6-gate-autopilot-cycles` (D: `AutopilotResumeTests`' set-aside test, M6_7_D); the refused-cast loop of round 1c (K, no name: `FightScenarioTests.Castable.cs`, ten tests); the journey's `travel:recall:no-caster` on the Throwaway (K, no name: `J1JourneyTravelTests`, a character no list names); the KillTask rig's kit (K, no name: `GearKitTests`, M6_7_K). Y and AA close no name.
  - the trip and the route (V, M): `r1h trip loop` (V, no name: `LogisticsCountersTests.Purse`, a counter holds a trip the purse cannot pay); the D70 follow-up, a failed hub hop falls back to the Refuge route (M, no name: `RungChangeTests`; the hop's live proof is owed to the rehearsal).
  - the skills row and the low rung (S, P, and the lead's live run): `skills-raise-live-proof` (`GameSkillsTabTests`, and the live raise `raise_check skill=36 ranks_before=5 ranks_after=6 ok=yes`); `m6-7 low-rung where-skip` (P, no name: `LowRungDeathStationsTests`; the live rerun is the lead's).
- **New TODO names** (19, each placed; 2 closed in item 7): `m6-behind-counter-start` (G, closed by Q) and `m6-climber-dance-lines` (X, closed by AD) are the two closed. Open, placed:
  - item 7: `m6-health-floor-unread` (R: Endurance or Max Health not in the description, logged) and `m6-health-floor-name` (R: the character's name unread at a spend, logged); the lead closes or re-places both at the gate.
  - item 10: `m6-way-home-via` (Z: the portal way home walks straight from the island's exits; a climber recalls home, so it is not taken yet), `m6-danger-planner-cost` (Z: the outdoor planner reads `danger_cells` as a soft cost), `m6-buff-stock-upper-rungs` (X: the Cave and up carry no protective stock line), `m6-climber-mastery-lines` (X: Life Magic Mastery Self I, not in the plan), `m6-climber-rejuvenation` (AD: Rejuvenation Self not valued for the dance), `m6-rest-heal` (AD: a heal inside the pull rest), `m6-dance-outside-fight-net` (AD: `ManaDance.Decide` presses with no net check outside the fight), `m6-protection-line-other-types` (X: a rung whose targets deal another damage type).
  - M7: `m6-7-i-door-back` (I: walk back to the door or the stop instead of a step), `m6-run-tag-host` (I and D: no host sets `AutopilotOptions.RunTag`, so the set-aside by tag has never run live), `m6-stair-top-start` (G: a body at a stair's edge by the hole in 0xA9B3010A plans down a stair it is past), `m6-outskirts-damage-types` (X: the outskirts' targets carry no `damage_types`; Armor Self only; no death there measured), `m6-way-home-fallback` (M: the way home has no fallback), `m6-lowrung-loopback-outdoor-fight` (D71: `LowRungDeathLiveTests` case (a), skipped by name; DoD 13's low-rung proof is the climber's own real deaths), `effects-page-click-select` (S: the effects page may have the skills row's double-select fault; unproven).
- **Placed other than the notes said** (the lead's list, under the away protocol): `m6-outskirts-damage-types` (X: item 8, now M7); `m6-protection-line-other-types` (X: M7, now item 10); `m6-climber-mastery-lines` and `m6-buff-stock-upper-rungs` (X: items 7 or 8, now item 10); `m6-climber-rejuvenation` and `m6-dance-outside-fight-net` (AD: items 7 or 8 and 7, now item 10); `m6-way-home-via` and `m6-danger-planner-cost` (Z: M7, now item 10).
- **Re-placed** (2 names from earlier items): `m6-facility-hub-rooms` from M7 to item 7 (D70; closed here); the Burrow's Female Tusker tusk (AC, D58) from the Burrow rung to item 9's round. `m6-first-tie-walk` is narrowed (U): the stop stays for a ground with no route at all.
- **Narrowed or kept open:** `m6-npc-indoor-bodies` (J: the Steward 0.85 m beside the line of the ramp's foot; item 4's later slices or M7, unchanged); `nav-static-footprint` (Q and G: only Ecutha's indoor row is closed; the outdoor statics stay open); `m6-abode-pits` (U: now also covers the way home below Lifestone Recall from the Abode and the Holding; item 11); `m6-ramp-step-down` (still open; Q closed the cave's probe, not the ramp); the seven `m5-*` panel names stay M7 (a reading of the plan had them as item 7; they are not).
- **Counts:** 28 rows closed (2 of them new in item 7 and closed in it); 19 new names (17 open and placed, 2 closed); 2 names re-placed; the narrowed rows above. The lead's section 8 record carries the test count.

**Added in item 7 after its doc pass (slices AB to AZ and the lead's own changes, 2026-11-05 to 2026-11-06; the doc pass of slice BA).** The names these slices close, narrow, re-place or introduce, each with its placement. Nearly every new name is a live read: gate A's climb proved the rules by running them, and what it did not meet stays open by name. "Item 7" below means gate A's next live rounds, which read each line and close or re-place it (the lead's call).

- **Closed** (the evidence: the test or the live line):
  - `m6-climber-rejuvenation` (AN, D96: bought to the highest level at 0.75; Mana Renewal IV and Regeneration IV learned live on stretch 9's sale trip); `m6-buff-pass-mana` (AN, D97: a pass never fails on mana, `BuffPassMathTests`; live 18 of 18 in 437 s); `f23-refresh-abort` (AZ, D97: `BuffCycle.Abort`, `FightAZTests`); `m6-outdoor-line` for terrain (AM, D104: `OutdoorLineDatTests`); `m6-outskirts-loot` (AR, D92: the loot rule at her level, section written, first read live owed); `m6-no-gauntlet-vendor` (AH, D82: the rung pin test, every ladder ground's Renald; gauntlets bought and worn live on stretch 2); `m6-tusk-pull` for the Burrow (new in AR, closed by AX, D100: the stand, `PullStand`; the line stays for a pull with no stand); `m6-gate-past-the-lodge` (new in AW, closed by AX: the Cave's gate, `CaveGateTests`); `m6-corpse-run-gate` (new in AW, closed by AY, D102: scripted); the audit's rows 2, 3, 12, 13, 15 and 19 (AR, as data or code) and row 30 (AY, D101); `m6-buff-components-early` narrowed to nothing by AT (components are kept by need, D105) and AU (the foci formula, D98).
  - The live findings of 2026-11-06 closed by a slice, no name of their own: the restart past a gate with a recall refused at 0xA8B5 for components (AV, D106); the Lodge's gate reading level n exactly, and the town NPC that kept her standing (AO, D89, D94); the Lodge ramp and the Refuge plateau sticks (AJ, D87, D88); the hub walk that took the Burrow's portal (AI, D86); the slowdown from the outskirts list (AI0, D85); the buy check that never saw a focus (AX, D98); the staged death's 16 bare minutes (AE and AG, D81, D84).
- **New TODO names, item 7** (live reads at gate A's next rounds; closed or re-placed by the lead):
  - the tusk and the Burrow: `m6-tusk-pull-live` (AX: does the client see the holder at 35 m from the stand, does a hit wake five as modelled), `m6-burrow-choke-live` (the survey's choke, kept), `m6-burrow-16-live` (AR: nothing measured at 16), `m6-burrow-exit-under-hall` (AR: the exit 0x57480100 lies past the hall and she holds a recall, so only a refused recall walks it), `m6-emergency-potion-live` (AR: the held potion drunk at the emergency line has no scripted test).
  - the rung and the gates: `m6-way-out-live` and `m6-pass-home-live` (AW: read `ladder: way out:` and `ladder: pass: place:` and a walk home), `rung-gate-line` (AO: a guard, closed when the gate's data is final), `m6-pack-hold-live` and `m6-corpse-gate-live` (AY: the first live drop-back and the first shut-gate corpse), `m6-body-apart` (AJ: the cause is proved live, the rule's own run is not), `m6-bought-unseen` (AX: watch it live).
  - the kit and the buffs: `m6-armor-buffs-live` (AK: the gate proves casts on robe and gauntlets, `armor_buffs=` and `damage_factor=` report-only), `m6-rest-lie-echo` (AN: the first live read of the motion check), `m6-drain-stamina-live` (AN: rule tests only), `m6-pass-cut-live`, `m6-component-unstocked` and `m6-trip-replan-after-sale` (AT: a trip's budget is read before its sale), `m6-recall-components-stock` (AV: Comfrey and Powdered Malachite are on no ground's stock line; a stock line on the town ground, or the recall left to the kit grant), `m6-tie-after-learn` (AS: a tie that does not link is logged, not retried), `m6-floor-only-live` and `m6-foci-refused` (AU: the floor-only set stays conservative after the foci; a refused focus is not retried this session), `m6-replace-live` (AH: the replace step is proved on the scripted ACE only; a real death from level 35, or a staged one) and `m6-replace-verdict-line` (AH: `replace=` is on the handler's line only; the lead's one-line addition after the next gate).
  - item 8: `m6-enter-check-tied-recall` (AN: the Lodge entry check runs on the rung change's `enter` leg only; a tied recall lands inside and the first pull's check holds her), `m6-keeper-attacker-reply` (AN: the vitals keeper stands at a hit and the guards answer; it does not fight).
  - item 10 (gates B and C): `m6-gate-past-the-cave` (AX: the Temple's band has no gate, so a shut Cave gate does not hold her past 31; closed by D135: every band from the Burrow up has a gate, `RungGateRuleTests`), `m6-cave-big-packs` and `m6-cave-pack` (AX, AY: 13 of the Cave's slots sit in packs of 7 or 8, 95% death even at Armor V and Protection V, and the pack count is an upper bound by distance with no line-of-sight read; a `hunt.keep_out` on those cells is the tool), `m6-cave-fight-live` and `m6-temple-fight-live` (AX: every fight number is a planning value), `m6-pack-past-the-cave` (AY: the Temple, Abode and Quarters still count one attacker), `m6-self-buff-lines-v-vi` (AK: the catalog stops at IV; the Cave's gate needs V), `m6-keep-off-all-walks` (AI: only walks to a portal carry the keep-off list, so a hub walk to a quest giver or a trip's stop can still be taken by a ring portal from level 15; proposed here because the hubs' other grounds are item 10's, the lead's call).
  - M7: `m6-orphan-standing` (AJ: a body that stands still shows no gap), `m6-outdoor-line-objects`, `m6-wall-stay-no-spot`, `m6-wall-stay-no-leg` and `m6-wall-stay-no-position` (AM: the outdoor line test does not read objects; the three wall-stay guards fall back to the old rule, logged), `m6-target-stamina-unread` (AN: an appraisal with no stamina is passed over by name; closed: docs/session.md section 190, 2026-11-22), `m6-pathwarden-gauntlet-spells` (AF: the spell book is absent from the world copy).
  - the owner: `m6-corpse-coin-server` (AY, D102: `corpse_destroy_pyreals` is on, so a dead player's coin is destroyed; a change is the server setting, then the data value).
- **Re-placed:** the Female Tusker Tusk, from item 9's round (slice AC under D58) back to item 7 (D100, the owner's decision of the evening of 2026-11-06); `m6-keep-off-all-walks` is a new name placed on item 10, above.
- **Kept open, the code or a test not yet changed** (this pass is docs only): `LowRungDeathLiveTests` case (a) still carries `[LoopbackFact]`: D71's "skipped by name until a host change" (`m6-lowrung-loopback-outdoor-fight`, M7) wants a `Skip` carrying that name, and `RungChangeLiveTests` (a) is stale (left by slice H) and wants a note: the next code slice or the lead. `AutopilotWatchdogs.BaseSeconds`' doc comment still reads "the death 900 (280 and the rearm's shopping)"; it should read "the death 900 without progress: the body moving 10 m (M6 7 AG)". `AutopilotOptions.RunTag` and the `--fight-seconds` catalog text stay as the lead's notes name them (`m6-run-tag-host`).
- **Not an item-7 name, said for the record:** the autopilot's `kills=` and `xp=` leave out a trip's fights (the gate's cycle 1 read `kills=1 xp=330` beside 42 trip kills of about 30,000 XP each): report-only totals, M7.

**Added in item 7 after its second doc pass (slices BB to BE and the lead's own changes, 2026-11-07; the doc pass of slice BF).**

- **Closed** (the evidence: the test or the live line):
  - `m6-quest-loopbacks-wield` and `m6-lowrung-loopback-book` (slice B: `CasterWieldTests`, `ClimberBookTests`; the live proof is owed to the lead's round; the loopback classes name `CasterWield` and `ClimberBook` as the shared helpers). After slice A merges, `TrophyLiveTests` (a) may place at the Refuge and (b) may run the go; the `TODO(m6-brighteyes-walk)` comments come out then.
  - The tusk's turn-in at the Lodge's rung (D107: live 2026-11-07 04:28 UTC, +100,000 XP, the title, the Aphus Lassel gem).
  - `TODO(corpse-quest-item)` has no tusk case (BD, read): Female Tusker Tusk 22423 and Male Tusker Tusk 22427 are Bonded and Attuned (`weenie_properties_int` types 33 and 114 = 1 in the world copy), ACE takes every Bonded item out of the death items (`@95ef426d WorldObjects/Player_Death.cs:502`; `:505` takes only Destroy, `:561` only Slippery), so a death cannot put the tusk on a corpse. The name stays for other quest items.
- **Slice BB** (live 2026-11-07 01:14 to 01:17 UTC: 47 hits and no bolt in the keeper's dance; the 23:58 death on the Lodge walk): the keeper no longer stands before a fight under fire (`autopilot fight-back:` line; the fight's needs are cut to the den), and the corpse trip is for need and safety (`handler: corpse trip:` line; `trip_abort=cell-unsafe` is new). Coin on a corpse is destroyed, so no walk for coin; `corpse_coin.min_item_value` (default 20,000 Value) sits beside `min_coin` in the ladder file.
- **Slice BC** (the bind step must not end a run; live `gateA-climb19`, 01:59 UTC): the bind took but Lifestone Tie was refused before the send (45 mana held, cost 50), the generic recovery tried the recall from the lifestone and was refused the same way, and the mana dance's 120 s cap stopped the run `failed:travel:recall-home`. Now `RestForSpell` rests in place until the spell's mana is held (one log line each side) before the tie and before the recall; a tie that cannot be cast or does not link is a logged `TODO(m6-bind-tie-mana)` with the station still ok (`tied=no`, `bound=yes`); a body already at home plans `TravelWay.AtHome`, not a recall from home. Holding all four foci changes Lifestone Recall to the foci formula (Copper Scarab and Prismatic Tapers, both outskirts stock lines). New: `m6-bind-tie-mana` (item 7, in code). `m6-recall-components-stock` stays open, narrowed to the full formula's Comfrey and Powdered Malachite (Cindrue sells both; no stock line, so no pack slot spent; the lead places it). Tests +5 default.
- **Slice BD** (no state's keeper stands under attack): one rule in one place (`AutopilotScenario.KeeperFight.cs`): in any state's keeper phase (Vitals, Peace) and any station's wait, on a ground, with a hostile on her, the keeper stops at once, she fights back until no hostile is in reach (stop reason `keeper-fight-back`) and the state resumes from its start; a logistics trip waits for the lull; a stop line with a hostile on her takes Lifestone Recall by name when payable, then the trip from home; a leave refresh ended by an attack is dropped. Evidence: `AutopilotKeeperFightTests` (26), the halted pass in `VitalsKeeperTests`, `FightAZTests`, `J3bStationTests`. The live case: gateA-climb20, 03:34 UTC, a counters trip asked with tuskers on her, thirteen leave lines each started and ended on a hit, no bolt, death at 03:37. The rule stands down by design for the retreat's way home, the urgent recall, the recall before a stop, a death not yet handled, a scripted death, the heal in place under the ground's retreat line, and a one-shot task.
  - New names: `keeper-fight-fix-phase` (the mana dance's fix phase runs a keeper pass with no hostile check; item 7), `keeper-fight-awake-read` (the read model holds no creature's target, so a sleeper in reach holds a state to the 45 s quiet cap; M7 unless a gate shows a cost). Other waits with no such check, named and not changed: the Trip state's way home through the travel seam, the audit's waits, the final settle, the death handler's stages (the corpse walk has its trip-fight), the build stations' regeneration wait.
  - Watch at the next gate, report-only: a lull needs no target within 20 m and no attack for 10 s; on a dense ground a counters trip may wait long; a trip held past a pack-full loot line is a reason to add a bound.
- **Slice BE** (D110): new name `m6-way-out-drain-row` (item 7, in code: the spell table holds no Drain Health Other I, so the way out stays off, logged; no gate reads it). The potion note: the Lodge keeps 2 and trips at 0, so nothing restocked the two drunk at 04:19; a lead's call whether the Lodge's `trip_under` stays 0.
- **New names from slices BB and BE:** `corpse-item-value` (ACE's drop line carries no Value: open the corpse or read the item table; item 7 or 8), `corpse-quest-item` (no quest item list yet; with the quest runner's tranche).
- **Holds and deaths** (D108, D109): the 21:17 and 23:27 deaths (2026-11-06, D103) and the 01:17 and 03:37 deaths (2026-11-07) do not count toward the big-pack hold; the 05:01 and 05:53 deaths do.

**Item 7's finish (the lead, 2026-11-08; D111, D112, D113).** Every name section 9 places on item 7, and every "live" name gate A left open. Evidence is the climb logs under `cache/m6/7/live` (37 runs, not tracked), or the code and test named. Names the sprint must read are listed as owed; the sprint's record closes or re-places each.

- **Closed, the live line seen:**
  - `m6-corpse-coin-server` (D111): the mod's `Lifestone corpse coin:` line; the saved value reads 0 by a read-only SELECT; the ACE log's corpse line at the staged death of 2026-11-08 17:14 UTC lists 17,840 pyreals on the corpse, with no "destroyed".
  - `m6-tusk-pull-live` (the Female Tusk taken by the pull, 2026-11-07 03:05 UTC, `pull: check before the shot`); `m6-way-out-live` (`ladder: way out:`, stretch 22's retreat, D110); `m6-pass-home-live` (`ladder: pass: place:`, 6 lines in 3 runs); `m6-armor-buffs-live` (`armor_buffs=` on 140 pass lines); `m6-rest-lie-echo` (62 checks, 2 no-echo, both named); `m6-emergency-potion-live` (not the two Mana Potions drunk at 04:19 on 2026-11-07, which were a buff pass's: the emergency line's own drinks are the three of round 1, 18:52:40 to 18:53:07, `emergency: potion: check after:`); `m6-replace-live` (the staged deaths of 2026-11-07 and 2026-11-08: `replace=robe+gauntlets`, bought and worn); `m6-foci-refused` (3 refusals, not retried, as designed); `m6-target-stamina-unread` (8 passed over by name, as designed).
  - `m6-pack-hold-live`, narrowed: the first drop-back ran live (2026-11-07 03:48 UTC, 9 awake); `pack: drop-back lifted` has not, and is owed to the sprint.
- **Closed, a guard that never fired in 37 runs:** `rung-gate-line`, `m6-bought-unseen`, `m6-component-unstocked`, `m6-tie-after-learn`, `m6-health-floor-unread`, `m6-health-floor-name`, `m6-bind-tie-mana`, `m6-way-out-drain-row` (the way out armed live, so the spell table holds the row). Each keeps its loud line.
- **Closed by a change or a read here:** `keeper-fight-fix-phase` (the recovery's mana dance gives way to a hostile, `AutopilotKeeperFightTests`); `m6-replace-verdict-line` (`replace=` has been on the handler's verdict line since slice AH); `m6-burrow-exit-under-hall` (as designed: she holds a recall, so only a refused recall walks it); `m6-floor-only-live` (as designed: the foci are held, the set stays conservative); `m6-recall-components-stock` (as designed: holding the four foci makes Lifestone Recall the foci formula, and its components are on the stock lines); `m6-quest-loopbacks-wield` and `m6-lowrung-loopback-book` (slice B, the wield seen live in round 1). The Lodge's Mana Potion `trip_under`: raised to 1 here and undone after the sprint: section 8's finish record (nine trips, 119 minutes, and the night's only death on one of them).
- **New:** the fight's pack count, `pack: fight peak: awake=<n> within 24 m` at each fight's end, report-only, an upper bound by distance.
- **Owed to the sprint, as read:** `m6-burrow-16-live` is closed (42 kills in 72 minutes at level 16, 35 an hour). Not seen in the night, so re-placed on the next live climb (a second sprint, else item 8's gate): `m6-burrow-choke-live`, `m6-corpse-gate-live`, `m6-drain-stamina-live`, `m6-pass-cut-live`, `m6-trip-replan-after-sale`, `m6-body-apart`, the pack hold's lift, and a corpse walked to for coin.
- **New from the sprint:** `m6-minutes-stop-safe-point` (item 8: the run's minutes rule reads only between cycles, so a run past its limit is cut by the launcher's timeout mid-walk) and `m6-ladder-quests-done` (item 8: `[ladder]`'s `quests_done` misses a turn-in made outside a stretch; `turn_ins=1` is the true line).
- **Re-placed:** `corpse-item-value` to M7 (the coin now gives a corpse its worth; an item's Value needs the corpse opened or an item table); `m6-death-rig-climber-vitals` to M7 (test-only, optional).
- **New from D114 and D115:** `m6-pick-by-sum-live` and `m6-scroll-components-live` (the next live climb: neither rule has run live); `m6-learn-trigger-components` (item 8: `LogisticsCounters.LearnDue` budgets for the scroll only, so a trip can be called and then hold the scroll for its components; the hold stops a loop); `m6-scroll-components-scarabs` (item 10: no Holtburg vendor sells Gold or Pyreal Scarabs, so V and VI scrolls are held by name until she carries them, which may slow her bolts at those levels).
- **Left where they are:** the rows placed on items 8 and 10 and on M7.
- **Placed by the owner (2026-11-08):** `m8-auto-equip-sets`, set-based auto-equip, placed M8. A draft exists in `cache/local-model/lm14-ladder-loot-equip/` (not checked by Claude).

- **New from the long round (the owner, 2026-11-09):** `m6-cast-before-stand` (after the long round): the spell effect fires before she has stood up. The log of the round reads the stand key sent, the change to magic mode confirmed 17 ms later, and the cast sent 23 ms after the key, with nothing checking that she is up. The fix is not a wait in the autopilot: it belongs in the client's own action path, the one a person and the autopilot both go through, so that a cast asked for while she is still getting up is held or refused the way retail's client does it and no caller can send it early (the owner: the client should enforce the correct behaviour on the player or the autopilot). The row's first job is to find in 11.6096 what retail's client really did, queued it until the motion finished or refused it, by function name and address, and in ACE `Player_Magic.cs` (`DoWindupGestures`, `DoCastGesture`), and copy that. Its second job: check whether other actions have the same gap, things the client lets the autopilot send that retail's client would have held or refused.

- **New from the long round's fifth start (item 8, 2026-11-10):** the quest timers file is named for the character's name, so a fresh `Qwinnie` read the last one's finished Lubziklan errand as `done-once` and never ran it (the long5 log: `due=no ... why=done-once ... last 2026-11-10T14:43:47Z`, a completion of the third start). Fixed in item 8: the file carries the character's guid and the run binds the timers to the character in the world, dropping another character's records by name (`QuestTimers.BindTo`, `JourneyContext.BindQuestTimers`; docs/session.md, the quest loader's persistence). New names: `m6-quest-timers-unowned` (a schema 1 file names no guid, its records are kept and logged; closes itself as files are rewritten), `m6-menu-timers-guid` (item 12: the menu's read-only load before a run does not check the guid), `m6-quest-timers-live` (the next long run: the `quest timers: check after: bound to` line read, and Lubziklan run by the fresh climber).
- **The sale before an errand (item 8, 2026-11-10; the local model's long4 idea, checked against the logs):** two of the long round's three errands began on a trip called for burden (138% and 141%) and both failed: one ran dry among the Cathedral's drudges, the other stuck at the hand-in with six jumps refused as too loaded; the one that began on a learn trip ran clean. A ladder errand called at the fight's trip now waits when her load is over the ground's trip line: the trip goes first and the errand is asked again from where the trip ends (`AutopilotScenario.ErrandWaitsForSale`, `ErrandAfterTrip`; the line `autopilot quest: key=<key>: check before: burden <n>% is over the trip line <m>%`). New name: `m6-errand-after-sale-live` (the next long run reads the line and the errand after the trip). Superseded by the owner's ruling of 2026-12-15: an errand does not wait for a sale (docs/autopilot-rules.md, "Errands do not wait for a sale"); the code is deleted. Still open from the same logs: an errand is called only at a way home, so at levels 10 to 14 one comes up about every 100 minutes (`m6-errand-own-trigger`, item 9: whether a due errand should call its own way home).
- **Item 17, the real buff bot and its bank (2026-11-21, D141-D144; section 3.3):** `m6-buffbot-real-character` and `m6-buffbot-stash` below are now item 17's stages R2-R6, the bank answering the stash with the owner's single words (`held`, `giveback`); `m6-real-bot-live` (R2's creation and kit and the brain's post and own lines ran live 2026-11-22; tells, rounds on another character, the bank's gives and her side are not yet seen live); the brain's loud stubs (R3c, R4b): `m6-real-bot-walk-back` (a failed walk back is a place), `m6-bank-unknown-arrival` and `m6-bank-unknown-giver` (an item with no give line, or a giver not beside the bot, is left banked for no one), `m6-real-bot-capacity`, `m6-real-bot-spell`, `m6-real-bot-vitals` (a read the brain cannot make stops it by name); `m6-real-bot-credits-carry` (the two bots keep their own credits until R6: Qwinnie's credits with the stand-in carry over then); `m6-bank-holdfor` (D144: a mule collecting her pieces, the 2026-11-15 `holdfor <character>` idea, stays open).
- **Item 14, the buff bot (2026-11-11, D124-D127):** `m6-buffbot-real-character` (a real second character on its own account, driven by the headless client: real mana, components and fizzles; it needs an account and a word in CLAUDE.md's accounts rule, both the owner's); `m6-buffbot-stash` (the owner, 2026-11-15, deferred at the weekly budget: the climber keeps every Major, Epic and Legendary cantrip piece (`m6/14-keep-cantrips`) and needs a mule; the bot holds them: she tells it `holdfor <character>`, gives the pieces, and that character later tells it `giveback` (and `held` lists them); bot commands are single words, never spaces; the fix for never losing an item is the real bot of `m6-buffbot-real-character` (its own server connection, run by a thread in the client, so ACE saves what it carries like any player's), not a mod-held store; the mule is a second character on the climber's account (ACE allows one character online per account, `AuthenticationHandler` AccountInUse); the climber's home visit gives the pieces she does not wear; until then they stay in her pack, about 680 burden an hour of her 17,850); `m6-buffbot-price` (closed by D138: a credit a round from level 60, a Platinum Scarab a credit); `m6-buffbot-profiles` (more words than the tuskers': a profile by ground and by element); `m6-buffbot-towns` (a bot in other towns, Oolutanga's Refuge first); `m6-buffbot-spell-words` (closed by D138: the bot's own cast says them); `m6-buffbot-reach` (closed by D138: a player's range rule, the round stopped and its credit returned past it); `m6-paid-bot-live` (D138: nothing of the paid bot is seen live: the hooks through the bot's own activation, the give and the credit line, a round's mana, fizzles and burns, the ten seconds, the walk to Archmage Cindrue through her front door and back, the trade and the state file across a restart); `m6-paid-bot-renew` (D138: at the stop's renew line of 45 minutes she pays up to four scarabs an hour, 62,000 pyreals; a renew line of its own for a paid round is the owner's call); `m6-gate-recall-castable` (a rung gate opens only when Lifestone Recall can be cast: the long round's first death, 2026-11-11, followed a recall refused for its components).
- **Item 14, the den run (2026-11-12, section 3.1):** `m6-den-run-live` (nothing of the run has been seen live: the route's walks are proved on the dats and the rules on the scripted server); `m6-den-run-drink-feet` (ACE lets a drink be drunk on the move; whether the client's body keeps its feet under the server's Drink motion is not measured); `m6-den-run-ladder` (the ladder file names no rung on `black-spawn-den-sho`: after the tie the den is reached by Primary Portal Recall, and which den the ladder's den rung plays is the ladder's to say); `m6-den-run-relaunch` (one attempt an order holds inside a run; the checkpoint keeps no mark of an attempt, so a relaunch with the switch is a new order); `m6-den-run-climb-verdict` (`tools/climb.ps1`'s verdict line is not taught the order's stop: the level up log's `autopilot done ... stop=den-run:tied` is the line to read); `m6-den-run-hub-doors` (the way inside the Desert March dungeon was planned with no server object: a door or a locked gate on it would be the hop's own named failure); `m6-den-run-other-dens` (the entrances 7242 and 7244 have no route in the travel file); `m6-den-run-tie-slot` (ACE keeps one primary tie: the den run's tie takes it from the ground that held it, and the next rung change to a tieable entry, the Temple 20-40's, ties there again and takes it back from the den; the autopilot's tie memory carries whichever came last. Keeping the den's tie needs a rule that the ladder does not tie elsewhere, or the secondary tie, which the catalog sells and no rule uses).

**Verdicts of the finalization sweep (F-1089; lines are those of master f8086cd22).** Every name below is still a live `TODO(` tag, found by `git grep -F "TODO(name"`; each is owned by the row of [m6-finalization.md](m6-finalization.md) named, or by Appendix B ([m6-finalization-todos.md](m6-finalization-todos.md)) where no row names it.

| Name | Verdict | Where, owner |
|---|---|---|
| `st16-academy-start` | open: a loud refusal when the CharGen areas hold no location in the Academy cell | `AcademyExitScenario.cs:82`; Appendix B |
| `st16-exit-wing` | open: a loud refusal for a portal cell outside the Academy's rooms | `AcademyExitScenario.cs:91`; Appendix B |
| `st16-moveto-settle` | open: a portal can still be moving 12 s after the use | `RoutePlay.Exit.cs:492`; Appendix B |
| `st16-refused-where` | open: the cause of the 2.3 to 2.4 m disagreement is not pinned | `RoutePlay.Exit.cs:490`, `AcademyExitScenarioTests.cs:470`, `ScriptedAceSession.cs:124`; F-0363 |
| `st16-quest-restore` | open: the caller verifies a restore the quest leg cannot | `RoutePlay.Quest.cs:284`, `:314`, `:315`; F-0363 |
| `st16-unmatched` | open: the walk's self echo count | `RoutePlay.cs:165`; F-0363 |
| `st16-which-portal` | open: a landblock with portals that cannot be told apart | `AcademyExitScenario.cs:28`, `RoutePlay.Exit.cs:233`, `:258`; F-0363 |
| `m4-p5b-build-character` | open: build-verify knows no build for a character | `BuildStations.cs:65`, `J3bBuildStationTests.cs:321`; Appendix B |
| `m4-p5b-build-dats` | open: build-verify needs the dats' XP table | `BuildStations.cs:57`; Appendix B |
| `loopback-start-frame` | open: the placement's rotation is the identity | `LivePlacement.cs:38`, `Net/README.md:35`; Appendix B |
| `m3-buff-transfer-row` | open: a loud failure for a spell with no transfer row | `BuffCycle.cs:2382`; F-0137 |
| `m3-stamina-regen-rate` | open: the test caster's regen is a stand-in, ACE's rate is not pinned | `ScriptedCaster.cs:179`; F-0137 |
| `m4-journey-den-graph` | open: the planner's test builds no den room graph | `J5bJourneyPlannerTests.cs:140`; Appendix B |
| `m4-travel-no-reason` | open: a loud failure for a leg that fails with no reason | `GroundExit.cs:212`; Appendix B |

The two names of F-1079, `m5-batch-figures` and `m5-leave-refresh-bound`, were closed in item 1 g (c12ba702e: the batch line, the leave bound and the trip seed from the long run); section 9 of the plan no longer lists them. The leave warning's own text still carries the second name (`FightScenario.Refresh.cs:878`, F-0157, F-1097).

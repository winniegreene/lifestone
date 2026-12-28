# Autopilot command contract

**Approved by the owner 2026-11-09, with the three decisions in section 14. Nothing here is built, and building it needs its own go.** Written from a
read of `m6/7` at `b9eab19d` (2026-11-06), then corrected after two independent reviews against the code. Its citations are pinned to `master` at `5966212e`, and
`check_citations.py` re-checks every code reference in the appendix against any later commit. Paths use `<repo>`, and nothing here is private, so this file can move into the repo's docs when the seam starts.

**M7 amendments (the owner's rulings of 2026-11-21; design in `docs/instructions.md`).** M7 changes four rules here on purpose. Each takes effect when its slice lands, and until then the text below stands:
- **Sequences.** "No sequences" (section 3) becomes groups: an ordered list of goals with `on_fail` and `after` only, and no loops or conditions (slice S3; `after` built in S4).
- **One Job at a time.** It becomes one active item, with the rest first in, first out, capped and deduplicated, in the one queue, `CommandRunner` (S3).
- **Restarts.** "Nothing is replayed after a restart" becomes: inbox files are never replayed, but accepted goals resume from the character's saved book after the start audit, each checked against the world first, and one already true counts as done (S4, built).
- **Grounds.** Decision 2 (section 14), alternates only, gives way to `hunt` on any ground with a profile, refused past the server's portal level limits; a shut safety gate is a warning (the owner's ruling 5, docs/instructions.md section 16, S6).

The new kinds `instruct`, `queue_edit` and `policy` (from M7 S7 built for pins and keeps) are command class, so they work in watched runs that pass both `--autopilot-steer-observe` and `--autopilot-steer-orders`. The MCP server becomes `src/Lifestone.Mcp` in the repository (S1). Sections 4 (safe points) and 7 (what no order can do) keep their rules: a person still wins, survival still ranks above every order, and fused errands end at home.

**M7 built so far.** S1 (2026-11-21): the read-only MCP server. S2 (2026-11-22): the live picture's new fields (section 8), the `sec` counters, events stamped with `boot` and a `place` kind, eight new `sheet` sections with optional `since` and `limit` (section 6), and the log flushed from the spool's thread. S3 (2026-11-22): the kinds `instruct`, `queue_edit`, `policy` and `exit` (command class, never Control; `exit` the owner's only, by the owner's ruling of 2026-11-22 that a model may ask her to log off and quit), the queue that holds what it cannot run yet, one stop for the models that never ends a person's work, and the MCP's act tools. S4 (2026-11-22): the character's saved queue (the order book, `user://autopilot/<stem>.orders.json`, bound only to her name and guid, one client per book) and its resume after the start audit, each order checked against the world first; the spool's keep list; `guard.boot`; the life split; one retry after a cut; `after`; `held:desk-closed`, also in a run that takes no command orders; and one desk reopen that lands the closed spool's unwritten writes first. `docs/instructions.md` section 16 records what the code changed from that design.

This is the one way anything outside the autopilot asks it to do something. A plain script, the MCP server and the owner all use the
same orders. The MCP server is a thin layer on top, so this contract comes first.

## The design in brief

- **Orders never drive the character.** They change what the autopilot does next. It keeps every reflex: fights, heals, retreats, deaths.
- **Four classes of order:** Probe (read something), Control (start and stop), Policy (standing rules), Job (one piece of work).
- **Orders wait for a safe point** and age out if none comes. Nothing waits on the model.
- **Every order ends in a named result.** Nothing fails silently. Files are never replayed; accepted goals resume from the character's book after the start audit, each checked against the world first (M7 S4).
- **A person always wins.** The kill switch and a typed `/stop` can't be overridden by any order.
- **Standing rules live in one overlay file** and reach the autopilot through only two seams, so the existing code stays nearly untouched.

### What changed from the plan after reading the code

| Plan said | Contract says | Why |
|---|---|---|
| Every order is validated in the server | Two layers. The server checks role and budget, the client has the final word on "legal now" | State moves between a check and a safe point, and only the client can see it |
| Add a new fight stop reason and arm per order | **No new fight stop reasons.** Reuse `ForcedTrip` and `MoveOnReached`, and re-seat at a lull | A reason with no arm stops the run with `failed:fight:unrouted-reason` |
| Re-seat through a `rung-moved`-style stop | A new `Reseat` built on the hand-back path, for same-ground changes | A stop with `ok=yes` marks the checkpoint `Completed`, which resets cycles and totals. A hand-back carries them |
| Quest-then-resume under `--autopilot-start` | **Keep `--autopilot-start`**, and let the desk claim the end of a run it started | An unattended run logs off and quits at `task-done:*`, so the first quest would end the session. Dropping the option would lose the soak's proven fault exit and stop file |
| No order to pick a hunting ground | New `use_ground`, limited to a rung's `alternates` | The owner asked for a way to choose the ground. The ladder already names alternates, but nothing at run time uses them |
| Hold a rung with a separate clamp | A field on `RungAsk`, read by `RungOwner` | A repo test fails any other caller, and the rung's gates and move-on logic then follow it for free |
| Live hook in the picker for deny | A new fight option, applied at the next seat | Every policy change then uses the same route |
| Pass an altered ground to the stations | An override layer inside `GroundCatalog` and `LadderLoader` | Stations keep only the ground's key and re-read the catalog, so an altered copy would never reach the fight, death or gear code |

**Built since (2026-11-17, `m6/long-run-orders`):** the command orders. A `command` order (29th kind, Job class) carries `args.line`, any line the chat's orders take (`docs/commands.md`): `trip`, `rebuff [self|bot]`, `quest <key>`, `ladder`, `home`, `den`, `pause`, `resume`, `stop`, `status`, `help`, `queue`, `cancel`, `clear`. `trip` and `run_quest` (`args.key`) are built through the same runner. The desk takes them only with `--autopilot-steer-orders=on`, which observe-only does not refuse. From M7 S4 a run without it also holds the desk orders its saved queue brought back, `held:desk-closed` for their life: its desk would neither follow them nor take their cancel. Their report stays `running` while the command is queued, waiting for its safe point or acting, and ends `done`, `failed`, `refused`, `expired` or `cancelled` by name. The safe points are this section's Known state and Lull, plus the errand fight's lull for a trip. An order taken there acts through `AutopilotScenario.Orders.cs`, which adds one fight stop reason, `order`, routed in `FightEnded`. `tools\order.ps1` drops an order and prints its report.

## 1. Rules

1. **Same path as the human (R2).** Orders only reach existing dial and scenario calls, which send through `IActionApi`. No server verbs, so
   `granted=0` stays true.
2. **Server-confirmed proof (R3).** An order is `done` only on evidence from the server: the spellbook, a worn slot, or the quest station's own proof.
3. **A person wins (R6).** See section 7.
4. **Localhost only (R1).** The desk opens only when the session's server is loopback, by the same check the automation already uses. It opens 5 seconds after the character is in the world, so its first work stays out of the login.
5. **Inert when off.** With `--autopilot-steer-dir` absent there is no desk and the overlay is null. A test proves every hook falls through.
6. **No client network.** Files only. `Lifestone.Client` stays free of file I/O (`ArchitectureTests`), so `OrderDesk` and the overlay rules are pure
   code there and file work sits in the Godot host. `StopFileWatch` polls on the game thread, which is fine every 5 s. The spool does more, so it gets
   one background thread, and its writes follow `UserDataCheckpointStore`: a temp file, then a move over the old one.
7. **Steering can't take the autopilot down.** The desk has its own `try`, separate from the host's: a throw inside the host's `try` disposes the whole
   dial. A desk fault closes the desk (`desk-closed`) and the run carries on. From M7 S4 it opens again once, 30 s after the fault (`TODO(m7-desk-reopen-s)`) and while the character is in the world: the
   closed spool's unwritten writes land first, then the reopened desk re-posts every report the closed desk still followed and goes on with the same boot and the next event `seq`. Until then desk orders not yet started are `held:desk-closed`, and the active one finishes. A second fault, a fault before any desk exists, or one whose spool thread did not stop within 1 s closes it for the process. If building a fresh scenario fails during a seat, that's a host fault, with
   the existing fault exit. If the harness dies, the character keeps playing by reflex.
8. **Text is data.** `why` is trimmed and logged, never sent to the server or shown in game chat. Orders hold no paths or commands.

## 2. Files

One run folder: `<repo>\cache\avatar\<run>\`, gitignored, because frames are retail-derived. The option is resolved by `OutputPaths.TryResolve`,
as the stop file is. Each file has one writer.

| Path | Writer | Contents |
|---|---|---|
| `inbox\<seq>-<id>.json` | harness | One order. Written as `.tmp` and renamed, so it is never seen half-written |
| `taken\` | client | Orders it has read, moved out of the inbox |
| `outbox\<id>.json` | client | The order's latest report, replaced atomically |

**The outbox stays small.** Every order, the gear page's read-only sheet reads included (one `mcp-<seq>-<pid>` order a panel read, about 3,000 an hour), leaves a report. The desk owns the clean-up (`SteerSpool`):

- **Retention.** An ended report stays one hour (`EndedRetention`): the MCP server and the page read a report within minutes of its order, a doll render's (which ends after its call answered) being the slowest, and ids are never reused. After that the tidy pass deletes it, with no archive: the order's outcome is in `events.ndjson`. It runs every 10 minutes, 500 files a turn, and never touches a running report, a kept id, or the newest 100 reports (the page reads her last drawn picture from the newest 50).
- **The start sweep is bounded.** It opens only reports written within 24 hours before the client started (the longest take-by is 86,400 s, so an order the last client left running is in that span), at most 1,000 a turn. Older ones are the tidy pass's, which reads them after the first picture is out: an ended one is deleted, one still running and written before this client started answers `refused:restarted` as the sweep would. The sweep still runs ahead of every write and of the inbox (S4): a report written first would be rewritten `restarted` by it.
| `status.json` | client | The live picture, every 2 s and on any change |
| `status-in-world.json` | client | The live picture as it last was while she was in the world (the same body), written with each picture in the world; after a log off `status.json` shows character select, and this keeps her last real picture |
| `events.ndjson` | client | Append-only event stream |
| `overlay.json` | client | The standing rules. The harness changes it only through orders |
| `sheets\<section>.json` | client | Every section, each with its own `at_utc`: a probe's answer, and a saved copy for a reader while the game is not running (below) |
| `shots\<name>.png` | client | Answers to `capture`, and `shots\doll-<stance>.png` to `doll_render` |
| `queue.json` | client | The queue's read-only mirror (the `queue` sheet's body), rewritten when the queue moves (M7 S3) |
| `mcp-writer.lock` | MCP server | The writer lock: the one server that may write act orders to this folder (M7 S1, S3) |

**The saved sheets.** `sheets\` always holds a recent copy of every section, with the section's default arguments (no `since` or `limit`; the newest rows of `chat` and `actions`), so a reader can answer while the game is not running.
- A timed pass starts every `OrderDesk.SheetSaveSeconds` (60 s) and writes one section a frame. It skips `nearby` and `vendor`, which describe only the moment, and any section a probe wrote within the interval: that copy holds the probe's own `since` and `limit` until the reader has read it.
- At a log off, while she is still in the world, and at the desk's normal close, every section is written at once, `nearby` and `vendor` too.
- Out of the world (character select, or before her description arrives) nothing is saved, so a copy never goes blank. A faulted desk saves nothing.
- A probe still builds its section fresh; a saved copy never answers one.

The saved queue is not a run-folder file. The order book, `user://autopilot/<stem>.orders.json` beside the checkpoint, is the client's own user data and belongs to the character, so chat-only runs, runs with no desk and renamed runs all keep it (M7 S4). Beside it, `<stem>.orders.json.lock` is held open with no sharing for the life of the client that binds the book: a second client of the same character binds none, and says so once in the log and the chat. A refused book (torn, a newer schema, another character's name or guid) is renamed `.aside`, `.aside2` and on, never deleted, and nothing is written over it until the rename lands.

The background thread polls the inbox every second and hands parsed orders to the game thread. The desk runs once a frame in
`AutopilotHost._Process`, between `TickStopFile` and `_logic.Tick`. Files over 64 KB are refused unread.

## 3. An order and its report

```json
{
  "v": 1,
  "id": "o-000142",
  "kind": "run_quest",
  "args": { "key": "tusk-male" },
  "by": "director",
  "why": "worth 2 levels at this rate",
  "issued_utc": "2026-11-07T04:12:09Z",
  "expires_s": 900,
  "guard": { "character_guid": "0x50000A12", "level_min": 22, "level_max": 31, "ground": "tusker-cave", "boot": 1764000000000 },
  "dry_run": false
}
```

- `guard.character_guid` is required on everything except `ping`. Level and ground are optional, and a stale order is refused by name.
- `guard.boot` is optional (M7 S4): the boot of the game whose `status.json` the order was written from, a whole number (else `bad-guard`, null included). The desk checks it
  first of the guards, before the guid: one that is not its own game's boot answers `refused:guard-boot`, so an order written onto a restarted game's last picture never acts. The MCP server
  stamps it from `status.boot`. A desk whose boot is 0 never refuses it.
- `expires_s` runs from `issued_utc`, between 5 and 86,400 seconds. It is the take-by only: the desk must take the file within it, or it answers `expired`.
  From M7 S4 an order that joins the queue lives by its own life (an instruct item's `life_s`, else 6 h), not its take-by; a `queue_edit` pause, which never
  joins the queue, keeps its take-by.
- `dry_run: true` runs every check, acts on nothing and answers `checked`. Automation-vision R6 asks for this, and it lets the bake-off replay
  orders safely.
- `id` is unique in a run. A repeated id returns the earlier report and does nothing. From M7 S4 that holds across a restart and a desk reopen for the ids
  the desk took over: one it answered or adopted from the saved queue is a duplicate (an event, the file taken), and an instruction item's id whose report is
  not on the disk is refused `bad-id`.

```json
{
  "v": 1, "id": "o-000142", "kind": "run_quest",
  "state": "done", "name": "task-done:quest:tusk-male", "detail": "the turn-in was made",
  "at_utc": "2026-11-07T04:31:40Z", "level": 24, "ground": "tusker-cave", "cycle": 3,
  "evidence": { "reply": true, "item": true }
}
```

### Lifecycle

```
received --> waiting --> running --> done
    |           |           '------> failed:<name>
    |           |---> expired
    |           |---> cancelled
    '-----------'---> refused:<name>
```

- **Within `running` (M7 S3, S4)** the report's name says where a queued order stands: `queued`, `held:<why>` (`not-running`, `not-job`, `resume`,
  `after:<id>`, `desk-closed`), `waiting` for its safe point, then the station's own names once taken. An order cut while taken goes back once to the queue's
  head as `queued`, then `held:resume` until the start audit and its read of the world, and only then `waiting`.
- **One Job at a time.** A second answers `refused:busy`. Policy orders don't queue behind a Job, and Control orders jump the desk.
- **The autopilot owns recovery.** If a death cuts a trip, the autopilot retries it by its own rules, and the order stays `running` until the
  trip ends or the run stops. From M7 S4 an order cut while taken (a death, a reconnect, a replaced run) is taken again once, reading the world first
  (`done:already` when its goal already holds); a second cut fails it `<token>:cut-again`, and a restart while it was taken counts as one. A failed station is
  not a cut. The autopilot's own re-takes inside a station are not counted.
- **After a restart** (M7 S4), the start sweep leaves the reports of the ids in the character's book: its live desk orders, their envelopes and every item
  of their groups, ended ones included. Once the sweep ran, the desk posts each one's current report, except an ended item whose final report is already on
  the disk, which stands; the live ones resume `held:resume` until the start audit. Every other unfinished order still answers `refused:restarted`, and an
  inbox file older than the client's start gets the same. Inbox files are never replayed. The book binds only once the character in the world has its name
  and guid: another character's login leaves it untouched. A book of the same name under another guid (a re-created character) is set aside: its items and
  lone orders answer `refused:guard-character`, and an envelope ends `failed:<first item id>:refused:guard-character`.
- **Groups, not scripts** (M7 S3, S4). A group is an ordered list of goals with `on_fail` and `after` only, and no loops or conditions. The harness
  composes groups and watches reports.

### Who checks what

| Check | MCP server | Desk |
|---|---|---|
| Schema and known kind | yes | yes, again |
| Known key (quest, spell, rung, ground) | yes, from the catalog | yes, from the embedded data |
| Role, and budgets | yes | no |
| Rate limits | yes | hard floors only (section 5) |
| Guard and expiry | yes | **final word** |
| `guard.boot` (M7 S4) | stamps it from `status.boot` | **final word**, checked first |
| The same intent queued, `expect_version` (M7 S3) | no | yes |
| Writer lock (M7 S1, S3) | yes: one writer per folder | no |
| The body read with the game's own readers (M7 S3) | yes, before any file is written: advice only | yes, again |
| Legal now | advice only | **final word** |

## 4. Safe points

| Point | Where | What's true there | Used by |
|---|---|---|---|
| **Frame** | `AutopilotHost._Process`, before `_logic.Tick` | Any mode | Probe, Control, writing the overlay |
| **Known state** | `KnownState`, after the `_deathPending` arm, beside `TaskArrow` | Present, audit finished, no corpse owed, no level-up spend in flight | Job, seat |
| **Lull** | `WatchFight`, a new last arm, after the `_keeperBack` return, read only when nothing else asked to stop the fight | In a fight, no hostile in reach (`HostileWatch.InReach`), no trip or death pending, no spend in flight, no pull stage running | Job, seat, rung read |
| **Dial done** | `AutopilotHostLogic.Tick`, after a run ends | Mode `Done`, nothing running | Starting the next run |

**Never cut:** a trip, a death, travel, portal space, a reconnect, audit stations, the final recall, or a run already `Stopping`. An order
just waits and may expire: from M7 S4 it waits until its own life (an instruct item's `life_s`, else 6 h). A keeper's fight-back and a trophy pull count as "never cut" too: the pull waits up to 420 s with nothing in reach, and cutting it wastes one of its two tries. Every existing `WatchFight` trigger ranks above the new arm, including stop rules, retreat, the counters and the health floor, so
an order can't hold any of them back.

The Known state arm must copy `TaskArrow`'s own guards. Death is only found below that point, so it stands aside for a dead body, for a place that's neither home
nor the ground, and for an attacker on the ground.

The new `WatchFight` arm does one of three things, and none needs a new fight stop reason:

- Asks for `ForcedTrip`, whose `FightEnded` arm already runs the trip. Its log text must not contain "forced trip", or the dial marks the once-a-run option as used.
- Asks for `MoveOnReached`, which ends the cycle so its check re-reads the rung.
- Sets a flag that a seat is ready. `Reseat` can't run inside `Step`, so the dial acts on the flag straight after `Step` returns, in the same frame.

## 5. The two ways a run changes

**Seat.** A fresh scenario on the same ground, with the current overlay. It's needed because `AutopilotKit.Create` builds the parts from the
arguments and the ground, and `AutopilotOptions.Task` is fixed for a scenario's life. A new `AutopilotHostLogic.Reseat(task, why)` works like
`/stop` then `/auto` in one frame, and:

- never counts as a person: no `interrupted=`, and no key unlock, because the mode stays Running and the keys follow the mode;
- carries the cycle, totals, seconds and task (`AutopilotCarry`), so the checkpoint isn't marked `Completed`;
- runs the start audit, as every start does;
- happens only at a Known state or Lull, and never with a trip, a death or a level-up spend in flight. A spend cut by a seat would be forgotten, because `_ladderSpendOwed` isn't carried.

`HandBack` refuses a Running dial, so its build step has to be factored out for `Reseat` to share.

**A seat must not look like a new run.** `AutopilotSeed` has to grow, or a seat does damage:

| Carried | Without it |
|---|---|
| The rung was already checked | A fresh scenario's first check treats a due move-on as `failed:rung-ground-mismatch` and ends the run. Carried, it takes the normal `rung-moved` route instead |
| Level already spent | Each seat spends again, and a refusal at a cycle start stops the run, unlike a refusal mid-fight |
| Trip loop guard, failed quests, buy-trip tried | The guards that stop retry loops are wiped, so a seat could restart a loop they had ended |
| Watchdog recoveries | The recovery limit stops firing across seats, though the cycle number is carried (a ground that failed her is set aside in the process's `ApproachHolds`, which a seat does not touch) |
| The book the last whole pass stood on (`_passBook`) | The Known state runs a whole start pass again, or walks home for one: 18 lines and about 7 minutes. Seats could then keep the character from fighting |

Several Policy orders coalesce into one seat. Hard floor: one seat a minute (`seat-rate`). That number is a first guess, to be set in the slice. Pins and keeps take no seat (M7 S7): each is in force at her next safe point's read, shown by `status.queue.policy.read_revision`.

**Rung move.** Changing ground reloads parts, so it uses the existing, proven route: `rung-moved:<rung>`, then `MoveOnRestart`, then `MoveOnNext`.
The plan's Risk 7 applies: while parts load, nothing heals or retreats. So rung orders need a Lull, and the existing refusal stops a hold that
leaves no targets.

Dial totals restart whenever a run ends with `ok=yes`, including at every rung move and every finished quest. **The harness keeps lifetime totals itself** from
cycle and `[ladder]` lines, and never treats `cycle` as a lifetime count.

### Where standing rules take effect

| Seam | Code | Rules |
|---|---|---|
| **Build** | At each seat, `AutopilotKit.Create` takes effective arguments, and `GroundCatalog` serves the effective ground for its key | deny, learn, stock, opener, tuning, protected items |
| **Rung** | `RungAsk` gains `Hold`, and `LadderLoader.WarMage` serves the effective ladder | hold, ground choice |

- **Why inside the catalogs.** Stations keep only `ground.Key`, and the fight, death, gear and buff code re-read `GroundCatalog`. Learn plans and the logistics counters
  read `LadderLoader.WarMage` directly, and `ScrivenerLearnPlan.RungOf` looks a rung up by ground key. An override layer at those two reads reaches all of them. Without it, a
  `use_ground` alternate would silently lose its learn trigger and scroll keeping. Both layers are empty when the desk is off, and tests must reset them.
- **Kit refresh.** `AutopilotKit` holds its ground and arguments in read-only fields, so these must become re-readable at each `Create`.
- **Three rung readers.** `AskRung`, the host's static `Asked` and `DeathHandler`'s corpse gate. The first two must read the hold. A corpse run ignores it: the corpse is where it is.
- **Override layers and tests.** `Lifestone.Client.Tests` runs in parallel, so a static layer needs `AsyncLocal` or a non-parallel collection, or "tests must reset them" races every reader of `LadderLoader.WarMage`. A copy of a `Ladder` must keep every field: its constructor's optional `StatCap`, `BigPack` and `CorpseCoin` would otherwise be dropped silently.
- **`raise_plan` fits neither seam.** `XpSpendRule` reads the static `MageTemplate.SharesAt`, from two builders: the trip and the level-up spend. It needs a parameter through both.

**Trap:** `AutopilotOptions` copies six fight options when the host installs (`EmergencyFloorPercent`, `EmergencySafePercent`, `EmergencyMarginPercent`, `LootOn`,
`HealDamageWeight`, `DrainUnderPercent`) and one death option (`AggroReachMetres`), while stations re-parse `_arguments`. Tuning must re-run `AutopilotOptions.FromArguments`
over the effective arguments, keeping `Job`, `Task` and `Buff`, or the fight and the vitals guard disagree.

## 6. The orders

Thirty-five kinds: the 29 below, `command`, M7 S3's `instruct`, `queue_edit`, `policy` (built for pins and keeps in S7) and `exit` (`docs/instructions.md` sections 3, 4 and 16; `docs/commands.md`), and `settings` (one line of her settings file, [session.md](session.md) section 220). The MCP server exposes them through one `order` tool, so the tool list stays short.

### Probe: no effect on the game, answered in a frame

| Kind | Args | Answer | Slice |
|---|---|---|---|
| `ping` | none | Report with the desk's state. Measures latency | 1 |
| `sheet` | `section`: skills, attributes, spells, buffs, inventory, equipped, quests, queue, gear, spellbar, nearby, chat, actions, house, vendor, armour, doll, recent (`SteerPicture.Sections`: each answers with `section` alone), examine, which needs `guid`, away, which takes `pieces`, and settings, her settings file; the timed save leaves out those three (`SteerPicture.AllSections`); optional `since` (a running total: chat and actions give the entries from it on) and `limit` (rows, from 1); a second `nearby` within a second is `too-soon`. `armour` is what her armour does to her: each part of the body against each damage type, each worn piece and each carried armour, clothing or jewellery piece; `away` is the carried piece's row for each piece the order gives that she does not hold (the shape of both: [instructions.md](instructions.md) section 16, "2026-11-26, the armour sheet") | `sheets\<section>.json` . `doll` and `examine`: below, "The doll and examine sheets" | 1 (M7 S2: queue to vendor, since, limit; 2026-11-26: armour; gear page: doll, examine) |
| `capture` | `name` (a token) | `shots\<name>.png`, and its main-thread cost in the report | 2 |
| `doll_render` | none, or `stance`: `combat` (the default) or `rest` | `shots\doll-<stance>.png`, her figure alone (below, "The doll picture"); refusals `bad-args`, `no-doll`, `busy`, `too-soon` (one every `OrderDesk.MinDollSeconds`, 10 s), `no-stance`, `no-figure` | gear page |

**The doll picture.** `doll_render` draws her figure for the gear page as the paperdoll draws it (`PaperDollFigure`: the same Setup, ObjDesc, camera, light and heading), drawn by a second `CharGenViewportBinder` into a 400x600 view that is never shown and clears to transparent. `rest` holds the paperdoll's rest pose. `combat` holds frame 1 of the ready pose of her combat stance: the stance is `CombatStances.Of` (ACE's `GetCombatStance` for what she wields), and the pose is that style's default substate and its cycle's first animation in her motion table (`DollStance`); a table without them is refused `no-stance`. One frame draws it; the game thread reads it back and frees the view, and the spool's thread writes the PNG with the engine's encoder. The report's evidence is `{"file","stance","width","height","utc","gear","main_thread_ms","setup_ms","pose_ms","readback_ms","frame_ms","style","style_assumed","transparent"}`. The game thread's parts are measured each: `setup_ms` makes the figure and its view, `pose_ms` is the binder's poses (the parts' meshes built), `readback_ms` reads the picture back and frees the view, and `main_thread_ms` is their sum; `frame_ms` is the whole frame that drew it. `gear` is `SteerGearHash.Of`, the hash the doll sheet carries too, taken when the render starts. `transparent` is the read-back's corner pixel. A render whose pose is not drawn within 30 frames fails `not-drawn`; one still under way `OrderDesk.MaxDollSeconds` (10 s) after it started has lost the spool's thread (it saves on every 100 ms turn) and fails `not-saved`, freeing the slot.

**The doll and examine sheets.** Both read the game's own windows through `ISteerDollUi` (a state contract, `Session/Contracts/SteerDollUi.cs`; `SteerDollWindows` over the gameplay screen gives it); a host with no in-game screen gives none, and their layout fields are null. Every `backgrounds` is the layout images the element shows, back to front (`GamePaperDoll.Layers`: a shown element's image, then its shown children, the higher z level first), each `{"image","x","y","w","h"}` in the panel's or window's pixels; `background` is the first of them, or null.

- `doll`: `{"panel":{"w","h","background","backgrounds"},"figure":{"x","y","w","h"},"gear","slots":[{"slot","shown","x","y","w","h","background","backgrounds","guid","name","icon"}]}`. Every box is the built element's from the dat layout, in the paper doll's (0x100001CD) pixels, origin top-left; `figure` is the viewport 0x100001D5. The paper doll has no image of its own: the panel's first image is the inventory page's art it sits on (the nearest ancestor with an image, 0x100005FF in the dats, so at a negative offset), then its own shown images outside the slots. A slot's images are its item cell's (the empty-slot art), there once the inventory page has shown. `shown` is whether retail's figure view shows the slot (`GamePaperDoll.FigureViewShows`: the nine armour slots are hidden while the figure shows, and a sigil slot shows only with its Aetheria bit). `slots` follow `GamePaperDoll.SlotTable`; a slot names the piece the doll shows in it (`GamePaperDoll.ShownIn`: the last worn piece covering one of the slot's bits), or `guid`, `name` and `icon` null. `gear` is `SteerGearHash.Of`, the `doll_render` report's.
- `examine` takes `guid` (`0x8xxxxxxx`, required: none is `no-guid`) and `appraise` (true or false); these two are the examine section's only (on another section they are `bad-args`). Refusals: `unknown-item` (the client holds no such object), `not-held` (neither worn nor carried), `no-window` (no examination window), `busy` (an appraisal is still awaited). The answer: `{"guid","name","appraised","appraised_utc","icon","window":{"w","h","background","title"},"lines":[{"text","color"}]}`. `lines` are `GameExaminePanel.ItemPageOf`'s, the window's own builder, each in the `#rrggbb` its colour index has in the item text's font colours (null when the list has none); `title` is what the window's title shows, the name. The window has no image of its own: `backgrounds` are its frame, title bar, close button and the item page with its dividers, the item page counted as shown and the creature and spell pages left out. An item with no appraisal answers `appraised:false` and no lines. With `appraise:true` the desk sends the client's Identify and reports `running:appraising`; the answer writes the sheet and ends `done`. No answer within the Identify's own timeout (`ActionPolicy.IdentifySeconds`, 5 s) ends `failed:appraise-timeout`; a refused Identify `failed:appraise-refused`; the server's not-found `failed:unknown-item`. `examine` is never in the timed or the closing save. An appraisal still awaited when the desk faults is ended `failed:desk-fault` by the reopened desk.
- `icon`, in both: `{"id":"0x06xxxxxx","u","o","t","e"}`, the item lists' composition (`GameInventoryPage.IconOf`): the gear page's `/icon/<id>?u=&o=&t=&e=`.

### Control: acts this frame

| Kind | Legal when | Calls | Done when | Slice |
|---|---|---|---|---|
| `start` | Off or Done | The host's press with `startedBy` set, so the run stays unattended | Mode is Running | 3 |
| `resume` | Interrupted by an order, never by a person | `HandBack` | Mode is Running | 3 |
| `stop_home` | Running | `_logic.Stop("steer-<id>")`, a clean stop that recalls home. The game stays open | `request:steer-<id>` | 3 |
| `stop_here` | Running or Stopping | `StopHere`. No recall, so the character stands where it is | Mode is Interrupted | 3 |
| `leave` | Running, Off or Done | Running: the stop file's path, which recalls home, logs off and quits. Off or Done: a new dial call that sets the same end, logging off where the character stands | Client gone. Used to yield to gates | 3 |
| `cancel` | Target is `waiting` | Takes it off the desk | Target is `cancelled`. Too late answers `too-late` | 3 |

**Launch with `--autopilot-start`.** That keeps the soak's tested ends: a run that fails logs off and quits with exit code 1, the supervisor restarts it, and the
checkpoint resumes it. A failed run isn't `Completed`. The one change is a new `AfterRun` hook, called in `Tick` before `DecideUnattendedEnd`. When a run the desk started
ends, whether `task-done:*` or `failed:*`, the desk claims the end: it reports the order, calls `UseTask(Job)` and starts the next run. `UseTask(Job)` is needed because
the chosen task sticks, and a later start would rerun the quest. Every other end behaves exactly as it does today.

Proposed: the director doesn't get `stop_here`, because it can strand a character beside a creature. Only `owner` and `drill` use it. That
rule would live in the MCP server's roles.

### Policy: standing rules, stored at once, in force at the next seat

`done` means stored. `status.dial.seated_overlay` shows when it's in force. For the `policy` kind's pins and keeps (M7 S7) there is no seat: `done:stored` means saved in the order book, and it is in force at her next safe point's read, once `status.queue.policy.read_revision` reaches its `revision`.

| Kind | Args | Effect | Refusals | Slice |
|---|---|---|---|---|
| `hold_rung` | `rung` | Superseded by the `instruct` kind `hunt` (docs/instructions.md section 3). Was: rung reads stop at that rung's top level, and a hold also suppresses a due trophy job (section 14) | `rung-above-level`, `rung-quest`, `rung-pending`, `rung-unfightable` | 5 |
| `release_rung` | none | Ends the hold | | 5 |
| `use_ground` | `rung`, `ground` | Superseded by the `instruct` kind `hunt` (docs/instructions.md section 3). Was: picks one of the rung's `alternates` | `not-an-alternate`, `alternate-pending`, `no-route`, `rung-unfightable` | 5 |
| `release_ground` | `rung` | Back to the rung's own ground | | 5 |
| `deny_spell` | `spell` | The picker stops offering it | `bolt-undeniable`, `unknown-spell` | 6 |
| `allow_spell` | `spell` | Removes a denial | | 6 |
| `learn_spell` | `spell` | Added to the learn list, bought on a later trip | `unknown-spell`, `no-scroll-vendor`, `known` | 6 |
| `set_stock` | `wcid`, `keep`, `trip_under`, `stop_under` | Adds or changes a stock line | `unknown-item`, `bad-levels` | 6 |
| `set_opener` | `target`, `line` | Sets a target's opener | `unknown-target`, `unknown-spell` | 6 |
| `raise_plan` | `shares`, `credit_order` | Changes the XP spend | `bad-shares` | 6 |
| `set_tuning` | `key`, `value` | One allowed option, inside its own bounds | `not-tunable`, `out-of-bounds` | 6 |
| `protect_item` | `guid` | Superseded by the `policy` order `keep` (docs/instructions.md section 16, S7). Was: never sold | `not-held` | 7 |
| `settings` | `section`, `key`, `value` (empty removes the line) or `action=reload`, `character`, `boot` | The owner can edit one line or use the [Gear page](gear-page.md#refreshing-autopilot-from-gear) to check (`dry_run`) or queue the saved settings and proved routes. Reload leaves the files intact. Follow `autopilot_reload.read_revision` in status for application. | `owner-only`, `no-settings-file`, `settings:<kind>`, `guard-character`, `guard-boot`, `reload-refused` | settings file |

- `hunt` steers the rung choice to its ground until its end, then back by her own rung. `RungOwner.Decide` refuses it only for a fact (her level unread, no profile, the entry portal's level range, a dungeon with no entry portal, a ground the fight cannot walk, a quest rung whose quests are not done); she fights by her own rung's plan, and a shut gate or a level outside the ground's band is a warning in the item's report (the owner's ruling 5). A fact that refuses it at a later read ends it, at the next lull when she is fighting; an end already met wins over the fact (docs/instructions.md section 16, S6 items 5 and 9).
- The ladder's only live alternates today are `tusker-cavern` (cave), `tusker-habitat` (abode), `tusker-temple-fort-tethana` and `tusker-barracks` (quarters), and
  `tusker-temple-fort-tethana`, `black-spawn-den-aluvian` and `tusker-quarters` (holding). `hills-citadel` is pending. All six are named in `travel-routes.json`, but no
  run has been there on one of these rungs.
- `set_tuning` candidates: the `--fight-loot*` family, `--fight-drain-under`, `--fight-drain-until`, `--fight-stamina-full`,
  `--fight-heal-damage-weight` and `--fight-emergency-*`. Run-shape options such as `--fight-seconds` and `--fight-ground` stay out, and so does
  `--fight-max-level`, because the rung sets its own cap.
- There's no rotation in the autopilot, so "add a spell" is three orders: `learn_spell`, `set_stock`, and `allow_spell` if it was denied. The
  picker may still not choose it, and no order can force a cast. The MCP server can wrap that as one `add_spell` call.

### Job: one piece of work, one at a time

| Kind | Args | How it runs | Done when | Refusals | Slice |
|---|---|---|---|---|---|
| `trip` | none | `ForcedTrip` at a Lull, or begun at a Known state | The trip's station ended well. A given-up trip never raises the count, so the order must watch `TripGivenUp` too and answer `failed:trip-given-up` | `no-lull`, `busy` | 4 |
| `errand` | none | Runs as `trip`, with no seat, so the task stays Job and keeps the keeper rule and the mana way out | As `trip` | `no-lull`, `busy` | 4 |
| `run_quest` | `key` | Seat with the quest task, only at a Known state at home, then back to the job | `task-done:quest:<key>`. The station has already proved it by the NPC's reply and the item | `ladder-quest`, `no-level`, `level-out-of-band`, `done-once`, `not-due:<utc>`, `unknown-quest`, `gate-shut:<rung>`, `busy` | 4 |
| `buy_item` | `wcid`, `count` | Added to the next trip's list | Item is in the pack | `no-home-vendor`, `no-coin` at the buy | 7 |
| `equip` | `guid`, `slot` | Station at home, in peace | Slot holds it | `not-held`, `cant-wield` | 7 |

*As built (M7 slice S5):* `buy_item` and `equip` are superseded by the `instruct` kinds `buy`, `get` and `equip` (`docs/instructions.md` section 3, and section 16, slice S5).
| `save_set` | `name` | Stores the worn pieces' guids in the overlay | Stored | `not-all-worn` | 7 |
| `wear_set` | `name` | Station using `Wield` and `MoveToPack` | Every piece worn | `piece-missing` | 7 |

- `run_quest`'s refusals are `JobMenu.Judge`'s own names. The desk also refuses `not-due`, which `UseTask` lets through, so an order can't cause a
  pointless seat, and `gate-shut:<rung>`, because the quest station reads neither the ladder nor `RungOwner` and `Judge` reads only the quest's own level. Without it, `tusk-redeemer` at level 20 walks to the Abode. The desk asks `RungOwner.CorpseRun` about the quest's hunting ground, and must cover alternates, for which that call answers `no-rung`. *As built (M7 slice S5):* the gate is the quest order's own read (`OrderGate`, alternates covered), not the desk's, and `CorpseRun` is not used; since the owner's ruling 5 a shut gate is a warning in the order's report, while the quest's level range (its entry portal's limits) still refuses.
- A one-shot quest task has the keeper rule and the mana way out off, by design: its stations fight back with their own legs. Starting only from home limits the exposure to what a person's menu choice has today.
- Only `pathwarden` keeps a server stamp, and the ladder runs that one. So `quest has` can't prove any quest this order can run.
- Slice 7 is a sketch and needs its own design pass. `SelfEquipJudge` swaps gear by its own judgement, so `equip` must pin pieces or the next trip undoes
  it. `SaleMemory.KeptAside` and `PackMemory.Rotation` live in process memory, so `protect_item` must seed them from the overlay at every seat, or a
  restart sells the spare set. *As built (M7 slice S7):* pins and keeps are saved in the order book, and `Wardrobe` and `OrderKeeps` are read from it at her safe point, not from an overlay. Off-home purchases aren't in v1 (*as built, M7 slice S5:* an order's `buy` stands at the catalog vendors in any routed place). `BuyTripStation` exists, but only for scarabs.

### Worked examples

| The request | Orders |
|---|---|
| Buy this spell and add it to the rotation | `learn_spell`, `set_stock`, `allow_spell` |
| Buy and equip this armor | `buy_item`, then `equip` (*as built, M7 slice S5:* one `instruct` with `buy`, then `equip`) |
| Run this quest now | `run_quest` |
| Switch armor sets | `wear_set` |
| Choose a dungeon | `hunt` (an `instruct` item, or `/hunt <ground> <minutes\|kills\|level\|item> <n> [wcid] [tries <n>]`) |

### Loot: keep, sort, sell, store (requested 2026-11-09; proposed, needs its own design pass)

The autopilot sets good finds aside by itself, with no model involved, and the model sorts the pile later. This adds a Policy kind `loot_rule` and the kinds `mark_item` and `store_items`, beyond the 28, once it's designed.

| Stage | What it adds | Starts from |
|---|---|---|
| **Keep by rule** | Any cantrip of a chosen tier (minor, major, epic, legendary), high spell levels, and quality floors such as workmanship, war bonus, armour and damage. It lives in the autopilot, so it works with the harness off | `KeepAsideRule` keeps only cantrips a ground names and a war bonus, and only casters, wearables and jewellery are appraised at the corpse. Weapons would need adding, and each appraisal costs time at the corpse |
| **Ledger** | Every kept item on disk, with the facts read when it was kept: name, type, spells, workmanship, material, value, burden, wield needs, why it was kept, where and when it was found, and its mark. `sheet loot` returns it | The facts must be saved at keep time. Appraisals sit in a bounded cache and a restart empties them |
| **Marks** | `mark_item`: `guid` (or several) and one of `sell`, `keep`, `store`. It replaces `protect_item`. The MCP server offers a filtered, sorted table, so the model reads a short list rather than the whole pile | The overlay. The kept list is process memory, and after a restart the sale re-derives it from the rule, where an appraisal is held. A hand-made mark has no rule behind it, so it needs the disk |
| **Selling** | Items marked `sell` go in the next trip's sale, under the existing sale rules | `SellRules`, `ResupplyStation.IsKeptAside` |
| **Pack pressure** | A limit and an overflow rule, so kept items can't crowd out the loot or the load line. What was left behind is named | `MageLootPlan`, `PackLayout`, the ground's `MinFreeSlots` |
| **Storage** | Buy or rent a house, travel to it, and move `store` items into its chests | Nothing in the client: M5's list has housing "not built, later". ACE has it, with purchase checks that apply by default: `house_15day_account` (refuses an account under 15 days old), rent, and level and allegiance needs by house type. Whether this server changes those isn't checked |

Until housing exists, `store` is recorded and acts as `keep`, so nothing is lost and no decision has to be made twice.

## 7. What no order can do

- Override the kill switch or a person's `/stop`. In `Halted`, or in `Interrupted` by a person, every order that would move the character answers
  `kill-switch` or `person-stopped`. Probes still work. This also covers `stop_home`, because `Stop` in `Interrupted` would hand the controls back.
  From M7 S4 they also empty the saved queue, written at once, and a model's saved order that would wait is refused `person-stopped` while a person holds the controls.
  - **New person hold.** A `/stop` typed while the dial isn't running records nothing today, so a later `start` would override the person. The dial must record a hold on
    any typed `/stop`, the panel button or the menu's stop row, in any mode. Only a person's own `/auto` clears it.
  - **The stop file** keeps its behaviour while a run is going. It ignores Off and Done today, so with the desk open it counts as `leave` in those modes.
- Force a cast, or deny the bolt.
- Change element. The fight casts only `ArenaProfile.WarLineName`, so a non-fire rung stops with `failed:rung-element-line`. Answer: `element-locked`.
- Send the character above its level's rung, or past a shut gate. `hold_rung` and `use_ground` get this from `RungOwner`. `run_quest` gets it only from the desk's own `gate-shut` check above. (*As built, M7 slice S5:* the quest order reads the gate itself, and since the owner's ruling 5 a shut gate is a warning; the server's portal level limits still refuse. *M7 slice S6:* the ordered hunt, which replaces `hold_rung` and `use_ground`, reads the gate itself at its take and at each way out, and a shut gate is a warning there too.)
- Run the ladder's own quests. Those are the rung's (`ladder-quest`).
- Use a server verb, touch the database, or log in. Re-creating the character is the supervisor's work, with no client running: `--scenario=climber-create
  --fresh-character`, then `--scenario=journey --journey=climber`, then the play host. Today those steps can only make Winnie on `test` (section 10).

## 8. Status and events

`status.json`:

```json
{
  "v": 1, "at_utc": "...", "seq": 8123, "run": "...", "build": "...",
  "character": { "name": "Qwinnie", "guid": "0x50000A12" },
  "session": { "phase": "InWorld" },
  "dial": { "mode": "running", "state": "fight:den-fight", "decision": "...", "next_trigger": "...",
            "cycle": 3, "job": "level up (rung cave)", "seated_overlay": 7 },
  "place": { "class": "ground", "cell": "0x5C4300F1" },
  "level": 24, "xp": { "total": 0, "unassigned": 0, "level_share": 0.0, "to_next": 0, "to_target": 0 }, "vitae": 1.0,
  "vitals": { "health": [0, 0], "stamina": [0, 0], "mana": [0, 0] },
  "rung": { "key": "cave", "ground": "tusker-cave", "reason": "band", "held": false },
  "stock": [ { "name": "...", "held": 0, "trip_under": 0, "stop_under": 0, "keep": 0, "rule": "normal", "call": "none" } ],
  "burden": 0, "capacity": null, "free_slots": 0, "pyreals": 0,
  "buffs": { "up": 0, "due": 0 },
  "overlay": { "version": 7 },
  "desk": { "open": true, "waiting": [ { "id": "o-000143", "kind": "trip", "line": "trip", "name": "waiting" } ], "running": null },
  "boot": 1764000000000, "audit_done": true,
  "queue": { "version": 42, "active": { "id": "o-000143", "kind": "trip", "name": "waiting", "progress": null }, "queued_n": 1,
             "next": [ { "id": "chat-7", "kind": "rebuff", "name": "queued" } ], "paused": null, "held": {}, "default": null, "lease": null },
  "threat": { "reach_m": 20, "in_reach": 2, "attack_reach_m": 40, "attackers": 1, "window_s": 10, "recent_hits": 3, "last_hit_s": 1.4, "last_hit_by": "Male Tusker" },
  "sec": { "inv": 12, "eq": 2, "spells": 1, "bars": 1, "buffs": 30, "skills": 4, "quests": 0 },
  "run_tally": { "started_utc": "...", "seconds": 5400.2, "autopilot_seconds": 5310.6, "cycles": 4, "kills": 212, "deaths": 1, "retreats": 3, "trips": 2, "spent_xp": 1500000,
                 "xp_start": 9000000, "xp_gained": 2400000, "level_start": 24, "pyreals_start": 31000, "last_kill_utc": "...", "last_kill": "You killed the Mosswart!" },
  "cursors": { "boot": 1764000000000, "events_seq": 812, "chat_total": 4410, "actions_total": 9120, "state_version": 2210334, "queue_version": 42 },
  "registry": { "version": null, "built": [ "trip", "sell", "..." ] }
}
```

`xp.level_share` is the fraction of this level earned, from 0 to 1, or null without the XP range.
`capacity` is her carrying capacity at current Strength with carrying augmentations, or null until
Strength is available. The armour sheet also gives known item burden on the piece itself.

M7 slice S2 (2026-11-22) adds, besides the fields above: `observe_only`; `place.landblock`, `xyz`, `indoors`, `place_key`, `place_name` and `ground_key`, with no run needed; `free_slots` from the pack's own read whenever the inventory's lists are known whole. `desk.waiting` lists the desk's orders not yet final and `queue` the runner's queue in brief: the active entry, a pause, the count and the next five (the whole queue is the `queue` sheet; `held`, `default` and `lease` fill in S3, S9 and S6). `threat` reads the one threat board: a lull is `recent_hits` 0, whatever list a creature is on. Each `sec` counter rises when the sheet it names would read differently. `state_version` rises with every change of the read model, positions included, so it is not a change signal. `boot` is the client's start, constant for the process: an event is named by `(boot, seq)`, and `seq` starts at 1 in each process. From M7 S4 a desk reopened after a fault keeps the boot and goes on from the closed desk's `seq` with no gap, tells none of the run's lines again, and starts each `sec` counter one above the closed desk's, never back to 0.

M7 adds two reads so a reader never does the sums itself. `xp.to_target` is the experience from `xp.total` to the total for `goals.target_level`, from the same XpTable list as `to_next`; it is null with no table, no target, or when she is at or past it. `run_tally` is what this game process did since the dial's first frame with a session (`started_utc`; the dial owns the one tally, so it counts while no desk is open, and is null only before that frame; not `run`, which names the run folder). `seconds` is wall time since `started_utc`; `autopilot_seconds` is the dial's run clock (`AutopilotScenario.SecondsUsed`, carried across rung moves), null with no scenario. `deaths` counts deduplicated `PlayerDied` notifications reconciled with the rise in the server’s lifetime death count since the first description. The event stream and recent samples use that same total. Replacing the scenario cannot add deaths. `cycles`, `retreats`, `trips` and `spent_xp` add up the rises of the dial's tallies (`Totals` plus `CycleTally`; `cycles` the cycles ended), so a rung move's new scenario, which counts from 0 again, loses nothing; a scenario the dial replaced is read once more first, and a hand-back's carried tallies are a new baseline, not a rise. `kills` counts the server's kill notices (GameEvent 0x01AD, `PlayerKilledSomething`) from the bus's own count: the open fight's kills count at once, before its cycle adds them. `last_kill_utc` and `last_kill` are the newest notice counted. `xp_start`, `level_start` and `pyreals_start` are read when her description is first known with a level, and `xp_gained` is `xp.total` less `xp_start`, never negative. A desk reopened after a fault goes on in the same tally, with what came while no desk was open (`SteerRunTally`).

`stock` is the trip trigger's own judgment of each line, read through the reading twin (`LogisticsCounters.OutlookOf`), the same one the HUD shows; it is an empty array until the counters have counted. `held` is what she holds; `trip_under` is the line the trigger judges against, not the profile's figure: the keep for a line she tops up for her hunt, 0 for a carried or suspended line. `stop_under` is the line's stop figure and `keep` the count a trip buys up to. `rule` is how the trigger treats the line: `normal`, `fills`, `potions-out`, `carried`, `floor-only`, `drinks-covered`, `account-only`, `skip-only` or `not-cast` (a scarab or taper of a character that casts nothing in the field). `call` is its call now: `none`, `due` (a trip is due for it), `held-back` (low, but the trip waits for the purse), `waits-for-trip` (low, bought on the next trip) or `at-floor` (the spells that use it are put away). A reader takes a line as low by `call`, never by its own sum; `v` is unchanged, since the fields are only added.

`dial` comes straight from the existing `AutopilotStatus`. Reading the rest must not allocate on most frames, because it's written from the game
thread's data on a timer.

`events.ndjson` has one JSON object a line, stamped by the client with time, level, ground and cycle. Most come from seams that already exist (`StateChanged`,
`ChatNotice`, `Stopped`, `Lines`):

`state`, `stop`, `level`, `death`, `retreat`, `trip`, `spend`, `learn`, `ladder`, `cycle`, `notice`, `gate`, `seat`, `reconnect`, `order`, `fault`.

`cycle` carries the dial's cycle and done lines, and `notice` its chat lines. Slice 1 emits all of these except `gate` (no seam yet) and `seat` (slice 3). M7 S2 adds `place` (entering or leaving a travel place) and stamps every line with `boot`; `item` comes in S3. The `lease` kind the design planned for S6 is not built: a hunt's moves reach a model through its item's report (the name `lease-armed`, `lease-on` or `lease-ending` and its detail), and its progress is the status's `queue.lease` (docs/instructions.md section 16, S6 items 12 and 15).

### The stats record

`--autopilot-stats-dir=DIR` (default `stats` beside the run folder, so `cache/avatar/stats`) holds one folder per
character, named by her guid in 8 upper-case hex digits (`50000A12/`). It covers one life of a character: it adds up
across game runs and a new guid starts a new folder. No desk, no record. One `StatsRecord` a process, beside the run
tally, handed to a reopened desk; it hears the session's bus, not a scenario.

`summary.json`, replaced in one step (a `.tmp` file flushed to the disk, then a move over it; the file work is the
play host's, `StatsFiles` in `AutopilotHost.Steer.cs`, as Lifestone.Client does no file I/O) every 60 s while she is in the world, at a
level-up, at the frame after a death and at every desk close, and read back at the next start:

```json
{ "version": 1, "guid": "0x50000A12", "name": "Qwinnie", "since_utc": "...", "updated_utc": "...",
  "seconds_in_world": 10800, "xp_first": 1234567, "level_first": 41,
  "kills": { "total": 812, "by_creature": { "Armored Tusker": { "n": 400, "last_utc": "..." },
                                            "<a whole text no form reads>": { "n": 1, "last_utc": "...", "unparsed": true } } },
  "deaths": { "n": 3, "by": { "Tusker Guard": 2, "unknown": 1 } },
  "hits": { "n": 2400, "crits": 130, "damage": 512000,
            "top": [ { "amount": 412, "spell": "Ilservian's Flame", "target": "Tusker Guard", "crit": true, "utc": "..." } ],
            "one_hit_kills": [ { "creature": "Armored Tusker", "health": 312, "health_source": "appraisal", "n": 140,
                                 "spell": "Ilservian's Flame", "last_utc": "..." } ] },
  "casts": { "Ilservian's Flame": { "id": 2170, "sent": 2600, "fizzled": 40 } },
  "levels": [ { "level": 42, "utc": "..." } ] }
```

`samples.ndjson` gets `{"utc":"...","level":41,"xp":1240000}` (total experience) every 60 s while she is in the world
and at each level-up. Where each number comes from:

- **kills**: GameEvent 0x01AD; the name is read back by ACE's killer forms (`DeathMessageText`, ported from
  `Entity/Strings.cs`). A text no form reads is kept whole with `unparsed` and logs `TODO(stats-kill-name)` once.
- **deaths**: `PlayerDied`; the killer from ACE's victim form (0x01AC) or broadcast form (0x019E), else `unknown`.
- **hits**: her own lines with an amount: `FightTally.TryOwnHit` (the dealt form, `SpellProjectile.cs` `DamageTarget`,
  and a landed Harm Other, `WorldObject_Magic.cs` 548) and `FightTally.TryPeriodicHit` (the damage-over-time ticks of
  `Monster_Combat.cs` `TakeDamageOverTime_NotifySource`, in `top` with the spell `periodic nether damage`,
  `periodic health damage` or `Surge of Affliction`). ACE sends those ticks only with `show_dot_messages` on, which is off
  on this server (`SELECT value FROM ace_shard.config_properties_boolean WHERE key='show_dot_messages'`: 0). ACE writes
  no line for a killing blow, so `damage` leaves the killing blows out. Melee and missile hits are not counted.
- **one_hit_kills**: a kill of a creature that took no damage line of hers before the notice. The notice names only a
  name; it is tied to a guid by the creature's death motion (forward command Dead, which `Creature_Death.cs` `Die`
  broadcasts in the same step), within 5 s either way (`DeathPairing.PairWindowSeconds`); an untied kill is counted and
  not judged (`TODO(stats-one-hit-untied)`). Her damage lines name a creature by name, so a line marks every creature of
  that name in the world: the hits above, a health drain's transfer line (`WorldObject_Magic.cs` 853), a melee or missile
  hit (0x01B1), and a damage-over-time cast at it (ACE's `Spell.IsDamageOverTime`, its ticks being silent). `health` is
  its health before the blow: from its appraisal (`appraisal`) or the last 0x01C0 share times the appraised maximum
  (`health_update`), whichever came last; null when neither is known (`TODO(stats-one-hit-health)`, once per name).
  `spell` is the last spell she aimed at it, null for none (a ring's kill).
- **casts**: `SpellCastSent`, published where the Magic lane sends 0x0048 or 0x004A; `fizzled`: `SpellFizzled`, the
  0x028A 0x0402 (or FailCast's UseDone 0x0402 alone) that settles the cast in flight. Keyed by the spell table's name;
  a spell it does not name is `#<id>`.
- **seconds_in_world**: the sum of the intervals between frames in the world, none over 5 minutes.

A summary of another version or guid, or one that cannot be read, is never overwritten: the record stops for that
character for the run, logged as an error.

`status.json` carries `"stats_record": {"root": "<the stats root, absolute>", "folder": "50000A12"}` while a character's
record is open, and null otherwise (no record, no character yet, or the record stopped), so a reader finds a root that
`--autopilot-stats-dir` set.

## 9. The overlay

```json
{
  "v": 1, "version": 7, "character_guid": "0x50000A12",
  "hold_rung": "cave", "grounds": { "quarters": "tusker-barracks" },
  "deny": [ "..." ], "learn": [ 0 ], "stock": [ { "wcid": 0, "keep": 0, "trip_under": 0, "stop_under": 0 } ],
  "openers": { "0": "..." }, "raise": null, "tuning": { "--fight-loot-walk-s": "15" },
  "protected": [ 0 ], "sets": { "name": [ 0 ] }, "buy": [ { "wcid": 0, "count": 1 } ]
}
```

- Written atomically by the client, and `version` rises on every change. Inside the client it's an immutable snapshot.
- Tied to the character's guid. A re-created character, an unreadable file or a newer schema sets the file aside and starts empty, as the checkpoint does.
- It survives client restarts, so the character's standing rules survive a crash.

## 10. Identity: needed before any of this runs on Qwinnie

The climber is a hard-coded name: `MageTemplate.ClimberName` and `AutopilotOptions.LadderCharacter` are both `"Winnie"`. It's used in two ways, and each needs its own fix.

**As a gate: does this character get climber behaviour?** This was one table of roles read by name; it is now the character's own settings file (`plays_as = climber` or `fighter`, [session.md](session.md) section 220, "Who she is"), made into a policy
(`CharacterPolicy.Of`) carried on the state (`GameState.Policy`), with `EngineRatchetTests` (`RoleAskedByName`, `NameAsMode`) and `ClimberIdentityTests` so no name check creeps back. The gates, now each a read of the policy:

| Area | Where |
|---|---|
| **Cheat-free guards** | `PlayerTools` (never granted), `JourneyScenario` (never placed in recovery) |
| Start and audit | `AutopilotHostLogic.RequiredCharacter`, `StartupAudit` |
| Buffs | `BuffCycle`, `BuffProfiles.For`, `RebuffHostLogic` |
| Supplies and spending | `LogisticsCounters`, `ResupplyStation.Learn`, `ResupplyStation.ScrollKit` (`m6/8`), `XpSpendRule`, `AutopilotScenario`'s floor-only lines, `ManaOrder.PicksByNet` |
| Death | `DeathHandler`'s corpse gate: a miss means no ladder, so she walks back behind a shut gate |
| Travel and stations | `JourneyTravel`, `RecallHome`, `JourneyStations`, `GearScenario` |

If a guard is missed, Qwinnie fails quietly, and a missed cheat-free guard would void `granted=0`, so this list gets a test rather than a promise.

**As a value: which character is this?** `ClimberCreateScenario` creates and purges that name, `JourneyPlans.Climber` fixes the name and the account `test`, `TestAccounts`
lists it, `HeadlessOptions` refuses `--character` for climber-create, and the server mod's `CharPurgeRules` (with the stand-in's copy) lists `Winnie` as a re-created name, so without a row the new copy can't purge its old self and section 7's re-create fails. These need the identity passed in, so `climber-create` and the climber journey can make Qwinnie on her own account.

Stock lists built for account `test` must also be derived per account, because the component formula hashes the account name. The new account touches `TestAccounts.cs`,
`Play.psm1` and CLAUDE.md's accounts rule, and `-AddAccount` needs the owner's go-ahead.

**Built so far.** The policy is the character's file's (`CharacterPolicy.Of`, laid on `GameState.Policy` by the host that read the file), and `GearScenario.WrongCharacter`, the grant gate and every other gate read it, with repository tests that fail any comparison to the climber name or a role asked by name. `--autopilot-climber=NAME` names the character the level up job plays and whose file is read (any name; the job stops by name unless the file says `plays_as = climber` or `fighter`), `--journey=qwinnie` is her journey, `--scenario=climber-create --account=qwinnie` creates her, and the accounts rule, `TestAccounts`, `Play.psm1`, `climb.ps1 -Climber` and the purge lists know her. Not built: per-account stock lists. The profiles' lists are sized on the account `test`'s formula, so components for schools she has no focus for may be wrong until they are derived for her account. The foci schools (War, Life) don't depend on it.

## 11. Testing without the model

| Level | What it proves |
|---|---|
| `OrderDesk` unit tests | Every order, in every mode, on an injected clock: legal, refused by name, expired, duplicate, restart |
| Dial tests over scripted stations | `Reseat` carries totals and guards, never counts as a person, never unlocks keys. A seat with a move-on due takes `rung-moved`, not a failure. A desk-claimed end doesn't quit, and every other end still does. A `/stop` typed while off blocks `start` |
| Spool tests | Torn file, oversized file, bad UTF-8, duplicate id, out-of-order files, read-only folder |
| Inert test | With the option absent, behaviour and logs are unchanged |
| Fault tests | A throw in the desk leaves the run going. A failed build during a seat takes the fault exit |
| Repo tests | No client file I/O, one rung owner, one climber predicate |
| Live drill by plain script | Every order on Qwinnie, effect read from the server, modelled on `ControlDrill` |

A plain script (`avatar\steer.py`) writes orders and reads reports. If it can run the whole drill, the MCP server can only add rules on top. It uses no second
slot, so none of this costs the queue anything.

## 12. Slices

| Slice | Delivers | Size |
|---|---|---|
| 1 | Option, spool, `status.json`, events, `ping`, `sheet` | S |
| 2 | `capture` | S |
| 3 | Desk, overlay store, Control orders, `Reseat` and the larger seed, `AfterRun`, person hold, safe points | M |
| 4 | `trip`, `errand`, `run_quest` | M |
| 5 | Rung seam: `hold_rung`, `use_ground`, the `LadderLoader` layer | M |
| 6 | Build seam: deny, learn, stock, opener, tuning, the `GroundCatalog` layer. `raise_plan` with its own parameter | M |
| 7 | Gear: buy, equip, sets, protection. Needs its own design pass first | L |
| 8 | Loot: wider keep rule, ledger, marks, selling what's marked, pack pressure. Needs its own design pass first | L |
| 9 | Storage: housing and chests. Client work the size of a milestone item, with its own design | L |

**M7 slice S8 as built** (2026-11-23; `docs/instructions.md` section 16). The `instruct` kind `villa` (`until` `step` or `owned`) is built: the villa schedule's next step, or each step in turn until the house is hers, taken at home at a safe point at the schedule's own pace, one step a take, never chained into the next. Added names: within `running`, `held:villa-pace:<token>` (`nothing-due`, `status-unread`, `step-running`, `not-started`; the detail names the pace and every step weighed); `done:villa:<step>`; `failed:villa:<step>:<reason>` (the station's reason, `death`, `left` or `cut`) and `failed:villa:cut-again`; `refused:villa-off`, `refused:not-level-up` and `refused:no-villa`. A model's order of any role at the purchase step answers `refused:not-built` with `TODO(m7-villa-purchase-decision)` in its detail; a person's `/villa` buys the villa. No status field is added: the hold shows in `queue.next[].name` and `queue.held`, and `registry.version` is the registry's new version.

**M7 slice S7 as built** (`docs/instructions.md` section 16). The `policy` kind's `pin`, `unpin`, `keep` and `unkeep` are built and the owner's alone (`refused:owner-only` for a director). Each answers `done:stored` once saved in the order book, or `done:already` when nothing changes. Its refusals are `bad-args`, `unknown-value`, `owner-only`, `no-orders`, `no-policy-holder`, `no-book`, `book-unbound`, `not-held` (a pin) and `policy-full`. `status.queue.policy` lists the pins and keeps, each with its claimants (`by`, a list), with its `revision` and the run's `read_revision`, and the gear sheet marks `worn[].pinned`. An `instruct` item that claims a pin (`equip` with `pin=yes`) is the owner's alone too: a director's is refused `owner-only` at submit. An item's `buy`, `get` or `hunt` until an item keeps what it fetches, claimed at its first ask; while no order book is bound to her a pin claim refuses the item `no-book` or `book-unbound`, and a keep claim is not made and is named as a warning on the item's report. An `equip` that would take off a pinned piece is refused `slot-pinned` at its take, or fails `wear:slot-pinned` at its wear step; a person's own wear is warned `slot-pinned:0x<guid>`. An item over the policy's cap is refused `policy-full` at submit.

**Retrieve and discard as built** (2026-11-24; `docs/instructions.md` sections 3 and 4). The `instruct` kinds `retrieve` and `discard` take `items`, 1 to 26 hex guids joined by commas, and are the owner role's alone (`refused:owner-only` for a director, at submit). Their names: `held:villa-pace:status-unread`; `refused:no-villa`, `refused:walk-missing`, `refused:not-in-storage`, and for a piece the buff bot holds `refused:not-built` (a retrieve, `TODO(m7-retrieve-koji)`) or `refused:koji-holds` (a discard); `refused:quest-material` (a discard); `done:retrieved:<n>` and `done:held-to-discard`; `failed:not-in-chest`, `failed:no-room` and `failed:take-refused`, the pieces taken still taken; `failed:retrieve:<reason>` and `failed:discard:<reason>` when the storage trip failed or was cut. The status field `queue.policy.discards` lists the discard list, `[{guid, name, by, utc}]`, beside `pins` and `keeps`; `queue.policy` is written while any of the three stands.

**M7 slice S5 as built** (2026-11-22; `docs/instructions.md` section 16). The `instruct` kinds `go`, `get`, `buy`, `equip`, `use` and `give` are built; the adjacent errand items of a group are one compiled quest from home. Added names: within `running`, `fused:<lead id>` (an item whose lead's compiled quest carries its work); `cancelled:go-alone:no-purpose` (a go whose act left the group before it was asked); the errand's own end, `errand-done:<key>` or `failed:errand:<key>:<first failed item's token>`, named in its items' report details while each item ends by its own result; `cancelled:group-failed:<id>` for the items an errand never reached. `failed:resume-uncertain` is now reached by a `give` or `use` that may have begun before a cut or a restart. A risk an order runs past (the owner's ruling 5) is no refusal: the item's report detail ends `; warning <token>: <detail>`, and a quest order's shut gate (`gate-shut:<rung>`, `gate:none`) is one.

**M7 slice S4 as built** (2026-11-22; `docs/instructions.md` section 16). Added names: `refused:guard-boot` (the order's `guard.boot` is not this game's); within `running`, `held:resume` (saved before a restart, or cut once: it waits for the start audit, then reads the world first), `held:after:<id>` and `held:desk-closed`; `refused:dependency-failed:<id>` and `refused:dependency-unknown:<id>` (the order `after` names ended other than done, or is not known); `failed:<token>:cut-again` (cut a second time while taken); `done:already` (a resumed or retried order's goal already holds); `failed:resume-uncertain` (a resumed kind whose effect cannot be read back; no built kind reaches it yet: slice S5 makes it reachable, above). `held:desk-closed` covers a desk closed by a fault (until its one reopen, or for the process), a run with no desk, and a run whose desk takes no command orders. A model's saved order that would wait answers `refused:person-stopped` while a person holds the controls. A book of the character's name written for another guid is set aside (never deleted): its items and lone orders answer `refused:guard-character`, and an adopted group's envelope ends `failed:<first item id>:refused:guard-character`. While another character is in the world the book is left unbound and untouched, its orders `held:resume` until its own character logs in. A screenshot still being saved when the desk faulted ends `failed:desk-fault` on the reopened desk; a Control order still running is re-posted `running:asked`.

**Slice 3 as built.** The Control orders act at the Frame point; one that hasn't ended yet reports `running` and is replaced by its end. Added refusal names: `wrong-mode`, `kill-switch`, `person-stopped`, `too-late`, `unknown-order`, `leaving` (the game is already on its way out). A person's stop also withdraws an order's press still waiting for parts and ends a `leave` in progress. A `start` the host refuses is answered and never quits the game. A stop that was asked now beats a rung move-on at a cycle's start, on every run, with or without the desk. Failure names on a report's `failed` state: `not-started`, and the stop or mode that came instead. `AutopilotHostLogic.AskSeat` makes a re-seat, and no order calls it until slices 4 to 6. `AfterRun` is a hook with no claimant until slice 4. `status.dial` also carries `person_hold` and `kill_switch`.

**Slice 1 as built** (`m6/avatar`, cut from `master` at `5966212e`). Refusal names beyond the kind-specific ones: `bad-file-name`, `too-large`, `restarted`, `unreadable`, `bad-encoding`, `bad-json`, `bad-version`, `bad-id`, `unknown-kind`, `bad-by`, `bad-args`, `bad-issued`, `bad-expiry`, `bad-dry-run`, `bad-guard`, `id-mismatch`, `guard-character`, `guard-level`, `guard-ground`, `not-built`, `unknown-section`, `not-in-world`. A file with no usable name gets an event and no report, because a report needs an id. An answered file stays in the inbox until its report is written, so a crash between the two leaves a file the next client refuses as `restarted`. `rung.reason` and `dial.seated_overlay` are null, and `overlay.version` is 0, until their slices.

Identity (section 10) isn't a slice of this system, but nothing runs on Qwinnie until it's done. Slices 1, 3 and 4 already give a steerable character. Each slice goes through
the project's slice process on `m6/avatar`, re-running `check_citations.py` first.

## 13. Not known yet

- **Nothing has run.** This comes from reading code, not from testing it, and one reviewer's read isn't a test.
- **The cost of a seat** in a live fight is unmeasured: the audit's length, and what a dropped fight loses. Loot waiting at a lull is likely lost, because a
  hand-back's checkpoint read comes back empty.
- **`use_ground` in play.** Whether each alternate is fightable at that rung, and whether the override layers reach every reader. Two were found by review, so there may be more.
- **Screenshot cost.** Today's capture reads back on the game thread. Slice 2 reports the real number.
- **Measured so far:** the desk costs 5 to 17 ms on the frame it opens and about 4 ms at worst after that, and the worst whole frame in the 3 seconds after it opens was 6 to 10 ms. A report takes about a second, which is the poll. Offline runs fail frame-time checks at about the same rate with it or without it: six alternating runs under the same load, closed 2 of 3, open 1 of 3. That is too few to say more.
- **The numbers here are guesses:** one seat a minute, the 2-second status, the 1-second poll, the 64 KB limit.
- **The code moved after this was written.** `m6/7` ended and merged, and `m6/avatar` is cut from `master` at `5966212e`. A second review against the newer code (`a415f337`) found nine gaps, folded in above: a quest order could pass a shut gate; `errand` and `run_quest` lost the new keeper rule and mana way out; a seat wiped `_passBook`, the retreat and recovery limits, and a spend in flight; the trophy job beat a hold; a pull could be cut; the identity list was short; the override layers race the parallel tests. It reads the code; none of this is tested. Sections 4 and 5 still need checking against the base again before slice 3.
- **`m6/8` is still moving** and rewrites the scroll buying rule (D116). `learn_spell` and `set_stock` must be read against that flow at slice 6, and a shopping list held only in run state would have to be carried by a seat.

## 14. Decisions (approved 2026-11-09)

1. **The director has no `stop_here`.** It gets `stop_home` only.
2. **Grounds are limited to the ladder's alternates in v1.** Other profiles can join later through `--avatar-profiles-dir`.
3. **General code, with only Qwinnie's run turning it on,** so Winnie's runs and a person's use stay possible later.

Open, decided at slice 5: **a hold against a due trophy job.** `RungOwner.Decide` overwrites the level with the job's rung, so today a due Female Tusk beats any hold. Recommended: a hold wins and suppresses the job, because the model asked for it and can release the hold.

## Appendix: code citations

Checked by `check_citations.py`. Paths are relative to `src/`, unless they start with `tests/`.

| File | Line | Text |
|---|---|---|
| Lifestone.Client/Session/Autopilot/AutopilotHostLogic.cs | 161 | var choice = RungOwner.Decide(LadderLoader.WarMage, ask); |
| Lifestone.Client/Session/Autopilot/AutopilotHostLogic.cs | 324 | public string? UseTask(AutopilotTask task, string by = TaskByMenu) |
| Lifestone.Client/Session/Autopilot/AutopilotHostLogic.cs | 554 | (Interrupted, Resumed, Halts, _forcedTripDone |
| Lifestone.Client/Session/Autopilot/AutopilotHostLogic.cs | 579 | public void Stop(string why) |
| Lifestone.Client/Session/Autopilot/AutopilotHostLogic.cs | 591 | case AutopilotMode.Interrupted when _session is { } session: |
| Lifestone.Client/Session/Autopilot/AutopilotHostLogic.cs | 616 | public bool HandBack(IGameSessionView session, string? stopWhy = null) |
| Lifestone.Client/Session/Autopilot/AutopilotHostLogic.cs | 659 | var carry = new AutopilotCarry(old.Cycles |
| Lifestone.Client/Session/Autopilot/AutopilotHostLogic.cs | 687 | public string StopHere(IGameSessionView session, string via = "/stop") |
| Lifestone.Client/Session/Autopilot/AutopilotHostLogic.cs | 776 | public void Tick(IGameSessionView session, double now) |
| Lifestone.Client/Session/Autopilot/AutopilotHostLogic.cs | 824 | if (IsMoveOn(_options, scenario.StopName, scenario.Ok, MoveOnStop) && MoveOnRestart(session, scenario)) |
| Lifestone.Client/Session/Autopilot/AutopilotHostLogic.cs | 911 | private void DecideUnattendedEnd(AutopilotScenario scenario) |
| Lifestone.Client/Session/Autopilot/AutopilotHostLogic.cs | 925 | var taskDone = AutopilotScenario.IsTaskDone(stop); |
| Lifestone.Client/Session/Autopilot/AutopilotScenario.cs | 848 | private ScenarioStatus KnownState(IGameSessionView session) |
| Lifestone.Client/Session/Autopilot/AutopilotScenario.cs | 888 | if (_deathPending) |
| Lifestone.Client/Session/Autopilot/AutopilotScenario.cs | 893 | if (_options.Task.Kind != AutopilotTaskKind.Job && TaskArrow(session) is { } task) |
| Lifestone.Client/Session/Autopilot/AutopilotScenario.cs | 2080 | private void WatchFight(IGameSessionView session) |
| Lifestone.Client/Session/Autopilot/AutopilotScenario.cs | 2145 | else if (TaskFightBackOver()) |
| Lifestone.Client/Session/Autopilot/AutopilotScenario.cs | 2157 | else if (LadderMoveOnReached(session)) |
| Lifestone.Client/Session/Autopilot/AutopilotScenario.cs | 2536 | if (reason == FightStopReason.ForcedTrip) |
| Lifestone.Client/Session/Autopilot/AutopilotScenario.cs | 2582 | if (reason == MoveOnReached) |
| Lifestone.Client/Session/Autopilot/AutopilotScenario.cs | 2600 | failed:fight:unrouted-reason: |
| Lifestone.Client/Session/Autopilot/AutopilotScenario.cs | 3480 | Completed = StopName is not null && Ok, |
| Lifestone.Client/Session/Autopilot/AutopilotScenario.cs | 329 | private readonly TripLoopGuard _tripLoop = new(); |
| Lifestone.Client/Session/Autopilot/AutopilotScenario.cs | 645 | public AutopilotSeed Seed => new( |
| Lifestone.Client/Session/Autopilot/AutopilotScenario.cs | 2719 | private ScenarioStatus TripGivenUp(string? why) |
| Lifestone.Client/Session/Autopilot/AutopilotScenario.Ladder.cs | 319 | var first = !_ladderChecked; |
| Lifestone.Client/Session/Autopilot/AutopilotScenario.Ladder.cs | 600 | private ScenarioStatus? LadderSpend(IGameSessionView session, int level) |
| Lifestone.Client/Session/Autopilot/AutopilotScenario.Ladder.cs | 1107 | private readonly Dictionary<string, string> _questFailed |
| Lifestone.Client/Session/Autopilot/AutopilotScenario.Jobs.cs | 85 | private ScenarioStatus? TaskArrow(IGameSessionView session) |
| Lifestone.Client/Session/Autopilot/AutopilotHostLogic.cs | 691 | if (_mode is not (AutopilotMode.Running or AutopilotMode.Stopping) \|\| _scenario is not { } scenario) |
| Lifestone.Client/Session/Autopilot/AutopilotHostLogic.cs | 1010 | t.Why.Contains("forced trip", StringComparison.Ordinal) |
| Lifestone.Client/Session/Scenarios/FightOptions.cs | 46 | public HuntingGround GroundProfile => GroundForTest ?? GroundCatalog.Get(Ground); |
| Lifestone.Client/Session/Scenarios/Journey/JourneyStations.cs | 640 | _fight = _fight with { Ground = ground.Key }; |
| Lifestone.Client/Session/Scenarios/Journey/JourneyStations.cs | 104 | plan.Character == Mage.MageTemplate.ClimberName |
| Lifestone.Client/Session/Scenarios/Journey/JourneyPlans.cs | 414 | MageTemplate.ClimberName, |
| Lifestone.Client/Session/Scenarios/Journey/JourneyScenario.cs | 887 | if (string.Equals(_plan.Character, MageTemplate.ClimberName, StringComparison.Ordinal)) |
| Lifestone.Client/Session/Scenarios/Journey/JourneyTravel.cs | 322 | if (string.Equals(_character, MageTemplate.ClimberName, StringComparison.Ordinal)) |
| Lifestone.Client/Session/Scenarios/Journey/QuestStation.cs | 444 | QuestDone = replyOk && itemOk && stampOk |
| Lifestone.Client/Session/Scenarios/Journey/ResupplyStation.Learn.cs | 157 | MageTemplate.ClimberName |
| Lifestone.Client/Session/Scenarios/ClimberCreateScenario.cs | 57 | _purge = new FreshPurge(MageTemplate.ClimberName, log, LogCategory); |
| Lifestone.Client/Session/Scenarios/GearScenario.cs | 158 | MageTemplate.CharacterName |
| Lifestone.Client/Session/Fighter/RecallHome.cs | 168 | MageTemplate.ClimberNa |
| Lifestone.Client/Session/Mage/LogisticsCounters.cs | 283 | _ladder = ground.Scriveners.Count > 0 && ladder.Rungs.Any( |
| Lifestone.Client/Session/Mage/ScrollKeepRule.cs | 228 | ScrivenerLearnPlan.RungOf(ladder, groundKey, q.Level) |
| Lifestone.Client/Session/Mage/XpSpendRule.cs | 290 | MageTemplate.SharesAt(q.Level), |
| Lifestone.Client/Session/Mage/BuffCycle.cs | 508 | MageTemplate.ClimberName |
| Lifestone.Client/Session/Mage/RebuffHostLogic.cs | 31 | MageTemplate.ClimberName |
| Lifestone.Client/Session/Autopilot/StartupAudit.cs | 522 | MageTemplate.ClimberName |
| Lifestone.Client/Session/Autopilot/AutopilotScenario.Ladder.cs | 139 | internal static LadderDecision DecideRung( |
| Lifestone.Client/Session/Autopilot/AutopilotScenario.Ladder.cs | 329 | failed:rung-ground-mismatch: |
| Lifestone.Client/Session/Autopilot/AutopilotScenario.Ladder.cs | 464 | failed:rung-element-line: |
| Lifestone.Client/Session/Autopilot/RungOwner.cs | 20 | public sealed record RungAsk( |
| Lifestone.Client/Session/Autopilot/RungOwner.cs | 107 | A rung above her level is no rung she can be sent to, whoever named it. |
| Lifestone.Client/Session/Autopilot/AutopilotJobs.cs | 86 | internal static (string? Refusal, long? Xp) Judge( |
| Lifestone.Client/Session/Autopilot/AutopilotOptions.cs | 19 | public const string LadderCharacter = "Winnie"; |
| Lifestone.Client/Session/Autopilot/AutopilotOptions.cs | 148 | EmergencyFloorPercent = fight.EmergencyFloorPercent, |
| Lifestone.Client/Session/Autopilot/HostileWatch.cs | 64 | public bool InReach(double now, out string what) |
| Lifestone.Client/Session/Autopilot/StopFileWatch.cs | 7 | public sealed class StopFileWatch |
| Lifestone.Client/Session/Autopilot/ControlDrill.cs | 13 | public interface IControlDrillHands |
| Lifestone.Client/Session/Contracts/AutopilotStatus.cs | 34 | public readonly record struct AutopilotStatus( |
| Lifestone.Client/Session/Contracts/PlayerTools.cs | 551 | _api.AllowClimberGrant |
| Lifestone.Client/Session/Mage/MageTemplate.cs | 474 | public const string ClimberName = "Winnie"; |
| Lifestone.Client/Session/Mage/FightPicker.cs | 443 | public FightPick Decide(in FightSnapshot s, double clock) |
| Lifestone.Client/Session/Mage/SelfEquip.cs | 164 | public sealed class SelfEquipJudge |
| Lifestone.Client/Session/Mage/PackLayout.cs | 538 | public HashSet<uint> Rotation { get; } = []; |
| Lifestone.Client/Session/Scenarios/Journey/ResupplyStation.cs | 42 | public HashSet<uint> KeptAside { get; } = []; |
| Lifestone.Client/Session/Grounds/Ladder.cs | 117 | IReadOnlyList<LadderAlternate> Alternates, |
| Lifestone.Client/Session/Grounds/HuntingGround.cs | 211 | public GroundSupplies Supplies { get; init; } = GroundSupplies.Empty; |
| Lifestone.Client/Session/Grounds/HuntingGround.cs | 283 | public IReadOnlyList<LearnLine> Learn { get; init; } = []; |
| Lifestone.Client/Session/Grounds/HuntingGround.cs | 703 | public sealed record StockLine( |
| Lifestone.Game/scripts/Session/AutopilotHost.cs | 106 | var options = AutopilotOptions.FromArguments(parsed) with |
| Lifestone.Game/scripts/Session/AutopilotHost.cs | 268 | TickStopFile(delta); |
| Lifestone.Game/scripts/Session/AutopilotHost.cs | 270 | _logic.Tick(session, PortalSpaceSetup.Now()); |
| Lifestone.Game/scripts/Session/AutopilotHost.cs | 370 | public string RunTask(AutopilotTask task, string by = AutopilotHostLogic.TaskByChat) |
| Lifestone.Game/scripts/Session/AutopilotHost.cs | 558 | private void UseRung(HuntingGround ground, int level) |
| Lifestone.Game/scripts/Session/AutopilotHost.cs | 589 | private MoveOnAnswer MoveOnNext(IGameSessionView session) |
| Lifestone.Game/scripts/Session/AutopilotHost.cs | 235 | if (_guard.Tripped) |
| Lifestone.Game/scripts/Session/AutopilotHost.cs | 283 | _logic.Dispose(); |
| Lifestone.Game/scripts/Session/AutopilotHost.cs | 824 | JourneyLegRunner.BuildParts(_plan, game, _loads.Spells, _arguments |
| Lifestone.Game/scripts/Session/AutopilotHost.Unattended.cs | 86 | if (_logic.Mode is AutopilotMode.Running or AutopilotMode.Interrupted or AutopilotMode.Halted) |
| Lifestone.Game/scripts/Session/AutopilotHost.Unattended.cs | 66 | OutputPaths.TryResolve(path, |
| Lifestone.Game/scripts/Session/AutopilotHost.Unattended.cs | 99 | var exitCode = _faultEnd ? FaultExitCode : _logic.UnattendedEnd?.ExitCode; |
| tests/Lifestone.Client.Tests/Repository/ArchitectureTests.cs | 200 | "System.IO.File", "System.IO.Directory" |
| tests/Lifestone.Client.Tests/Session/Autopilot/RungOwnerRepositoryTests.cs | 11 | public sealed partial class RungOwnerRepositoryTests |
| Lifestone.Client/Session/Autopilot/AutopilotScenario.Retreat.cs | 165 | private bool WayOutOn() |
| Lifestone.Client/Session/Autopilot/AutopilotScenario.KeeperFight.cs | 52 | private bool KeeperGivesWay |
| Lifestone.Client/Session/Autopilot/AutopilotScenario.cs | 307 | private int? _passBook; |
| Lifestone.Client/Session/Autopilot/AutopilotScenario.Ladder.cs | 729 | private bool _ladderSpendOwed; |
| Lifestone.Client/Session/Autopilot/AutopilotScenario.Ladder.cs | 790 | private void LadderSpendCut() |
| Lifestone.Client/Session/Autopilot/AutopilotWatchdogs.cs | 25 | private int _recoveries; |
| Lifestone.Client/Session/Autopilot/RungOwner.cs | 110 | var job = named is null ? TrophyJob(ladder, ask) : null; |
| Lifestone.Client/Session/Mage/DeathHandler.cs | 1541 | var gate = RungOwner.CorpseRun(ladder, new RungAsk( |
| Lifestone.Client/Session/Vitals/ManaOrder.cs | 378 | public static bool PicksByNet |
| Lifestone.Client/Session/Scenarios/FightScenario.Pull.cs | 136 | memory.NoteTry(stand.Quest); |

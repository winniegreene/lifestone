# The thinking thread

The owner, 2026-11-22: the decision work in the background must never interrupt the rendering, and runs at a lower
priority so it never takes the machine. This note is how the code does that. The measurements behind it are in the
commit messages of `m6/thinking-thread` (sprint 15's long frames, the plans' times, the warm-up's times).

## 1. The thread

`Lifestone.Client.Scheduling.ThinkingThread`: one dedicated background thread, `lifestone-thinking`, at
`ThreadPriority.BelowNormal`, with a 16 MiB stack (as the world walk's planner threads). It runs one job at a time.
A queued walk or pilot plan gets priority over waiting background work such as outfit reference maps.
The running job finishes first. Both queues preserve submission order, and after eight foreground jobs
a waiting background job gets a turn. So the thinking never takes more than one processor, and it runs under the game's own main and render
threads, the local server and every other program at normal priority. The thread starts with the first job. One
exception: the outfit search scores on up to four cores at below-normal priority (the owner, 2026-12-11). Its job
shares its loops with three helper threads of its own at `ThreadPriority.BelowNormal` (`BelowNormalGang`,
`OutfitSearch.Cores`) and ends them when it ends ([rating.md](rating.md) section 13, "Off the game thread").

## 2. Holding jobs and the hold

A plan reads the walk map (`NavMap`, "not thread-safe" by its own remarks), the room graphs and their memos, the runner's
creature and NPC layers and its scars. None of these may change while the plan reads them. One rule, enforced in one
place, keeps them still:

1. A runner queues its plan during the autopilot's frame (`ThinkingThread.Queue`). From then on `Computing` and
   `HoldsDecisions` are true.
2. After the frame, the autopilot host hands the queued jobs to the thread (`Start`) and waits for them up to
   `AutopilotHost.ThinkingWaitMilliseconds` (8 ms, half a 60 Hz frame). A plan back by then is taken up in the next
   frame with no stand.
3. Each frame begins with `Pump`: the game-thread part of each job that ended (the map's loan returned).
4. While `HoldsDecisions`, `AutopilotHost._Process` runs none of the autopilot: its decisions wait, while the frames
   are drawn, the network read, the physics stepped and the sound played. The end of each wait is one line:
   `autopilot: the decisions waited for the thinking thread; the frames went on ms= frames= job= stats=`.

Nothing of the autopilot runs while such a plan computes, so no decision code touches what the plan reads. The one writer
outside the autopilot is the player's collision streamer, which drops a landblock's walk tile when it lets the landblock
go (`HeadlessStreamer.OnReleased`). The map covers that itself: while lent (`NavMap.Lend`) every attach and detach waits,
and the loan's return applies them in order; the version does not move while it is lent. The runner reads the map's
version inside the job, so a horizon route still replans for tiles that came while it planned.

**A job only its asker waits for** (`Queue(..., holdsDecisions: false)`) is queued, handed over and settled as the
others, and `Computing` is true for it, but `HoldsDecisions` is not: the autopilot runs on. It is for work that reads
only what its asker alone touches. There is one: the pilot's plan of the fight's walk (section 3). The end of each is one
line: `autopilot: a walk's plan was made on the thinking thread; the decisions went on ms= frames= job=`.

A job that does not hold (`ThinkingThread.Run`) is handed over at once and keeps nothing waiting. It may only touch what
no frame touches while it runs. The leg's rooms warm-up (`JourneyLegPlanner.RoomsWarmUp`) is one: the leg waits for it,
and it runs in turn with the plans.

## 3. A walk's first plan

`NavRunner.PlanOrQueue` sends to the thread only the plan a run makes while it has no route: its first (`why=start`), and
the plans after a wait for tiles (`why=tiles`) or for an NPC in the lane (`why=npc-in-lane`). In each the body stands.
The work is split three ways:

- `PreparePlan` (the game thread): the creature layer from its feed, the kept portals, the jump reach and plate speed,
  the scars' discs, and the NPC bodies' feed read (`NpcBodies.Fill`). The game's objects are read only on the game thread.
- `ComputePlan` (the thinking thread, the map lent): the path with the NPC bodies (`PlanPath`, rebuilt from that read by
  `NpcBodies.Rebuild`), the plan's map line, the map's version, and the kept portals' check with its plan without the
  list (`KeepOffFailure`). Its log lines measure distances from where the body stood when the plan began, never the live
  body.
- `FinishPlan` (the game thread, at the first step after the job settled, `TakePlan`): the counts, the named failures and
  waits, the route, its doors, the confirm.

`Plan` runs the same three in one step. Every other call site uses it, and so does every host without a thinking thread.

**The raised start's check.** Before a leg makes its runner, it checks with a bare plan over its source whether the body
stands raised on a counter (FC-a2, `JourneyRunLeg.BeforeRun`). With the body's thinking thread
(`IJourneyLegBody.Thinking`), that plan is a holding job too, with the walk map lent. The next step takes it up
(`the raised start's check plan came back from the thinking thread compute_ms= waited_ms=`) and goes on with the same
source and goal (`BeginRun`): the step off the counter, or the runner. Without one, it plans in the leg's step.
The replans of a walk stay in their step: the body is running, and they have their own follow-ups in the same step (a
replan that reproduced the refused path, the stuck ladder's reset).

**The pilot's plan.** A route the ghost pilot takes (docs/wayfinding.md, "The ghost pilot") has its whole key plan made on the ghost before the
first key. With the thread that is a holding job too (`pilot <name>`), queued in the step that takes the route's plan up, after the game thread
has synced the mirror world, read her weenie into `PilotWeenie` and copied her body (`GhostPilotHost.TakeLive`). The job steps only ghosts in the
mirror, which nothing else touches while it runs. Her keys stay as they are while it runs: the plan begins with a lead, the keys she holds for the
steps its making takes, and the runner joins it at the step she has reached (docs/wayfinding.md, "The lead"). In a dungeon a route begun on the
run is planned there too, when the lead runs clean; on the land it stays the other steerings'.

**The fight goes on while its walk's pilot plans.** The fight's walk queues its pilot's plan as a job only it waits for
(`NavRunnerOptions.PilotPlanHoldsDecisions` false, given by `GodotJourneyRunnerHost.FightWalkOptions`). The autopilot's frame runs, the fight
decides, and the walk is ticked with her keys as they are until the plan is back. Three rules keep the mirror the thread's alone meanwhile:

- `GhostPilotHost.Planning` names the job. A runner of the same body that is not its asker leaves the pilot alone while it runs: standing, she
  stands on; with a key held, the step is the other steerings'. One line: `the pilot is planning another walk on the thinking thread: this one waits for it`.
- A pause or a cancel with the plan out tells the thread to drop it (`GhostPilot.GiveUp`): it ends Declined at its next decision, and the leg
  begun next is planned anew.
- The runner takes the plan up only once its job has ended, as before.

The route's own plan of a fight leg still holds the decisions. It reads the ground's room graph, which the fight reads and patches in its own
step (the tour's distances, a stuck spot's patch, a leg's begin): `TODO(thinking-fight-route-plan)`. The journeys' pilot plans hold the decisions
as before.

**A slow plan stands the body.** A plan not back within the wait runs its slow part on the game thread
(`NavRunner.PlanSlow`): every key released, and one line,
`the plan is on the thinking thread: the body stands until it is back (the frames go on)`. A body never runs on keys no
step steers. When it is back: `the plan came back from the thinking thread compute_ms= waited_ms= stood=yes|no`.

**Named failures.**

- A plan whose work throws ends the run `Failed`: `no path: the plan failed on the thinking thread: <type>: <message>`,
  with an error line and its stack.
- A run started again while its plan computes throws (a host that broke the hold), and the autopilot's fault guard stops
  the run.
- A plan queued and never handed over within `NavRunner.PlanNeverStartedSeconds` (5 s: a host that does not call
  `Start`) ends the run with `TODO(thinking-not-started)` and gives the map back.
- A job that has run 10 s is named once: `TODO(thinking-long-job)`. The decisions still wait for it; the frames go on.

**Who has it.** Only the autopilot: `AutopilotHost` -> `AutopilotKit` -> `JourneyLegRunner.BuildParts` ->
`GodotJourneyRunnerHost` -> `NavRunnerOptions.Thinking`, on its journey walks and on the fight's walk (`ground-walk`). The
journey check, the climber's start, the fight and hunt checks, the headless host and the offline rigs pass none, and plan
in their step.

## 4. The console copy

`Lifestone.Client.Diagnostics.ConsoleCopyQueue`: the console copy of every line below an error is printed by one thread
of its own (`lifestone-console-copy`, below normal), in the order the lines came. The game thread only hands the line
over. A console that stops reading (a selection in its window, a full pipe) blocks that thread, never the game.

Past 20,000 lines waiting, the copy leaves lines out, counts them, and once it has caught up prints
`[log] the console copy left out N lines while the console was not reading; lifestone.log has every line`.
lifestone.log is written as before, under its lock, and always has every line. Errors are still pushed on the game
thread. At shutdown the copy prints what waits (up to 2 s), then nothing more.

## 5. The Town Network worked out ahead

`JourneyLegPlanner.HubWarmUp` fills the Town Network's rooms memo ahead with the walks its legs take. Each walk goes from
one of the rooms a hop drops her in to the front of one of the network's portals: the hop's own front, front room and
kept portals, as `PortalHopLeg` walks them. Each is planned bare and with the portals kept off.

`GodotJourneyRunnerHost` starts the warm-up when the autopilot's walks are made (the run's start), on a thread of its own
below normal priority (`LowPriorityWork`, `lifestone-hub-rooms`), while the run's first stops go on (the Academy, the
buff bot). It holds nothing, and the game thread does none of its work: the warm-up loads the hub's cells, makes the
memo, works the fronts out and plans, all on its own thread. The planner takes the memo up at its next ask for that
landblock (`CellsOf`, `RoomsMemoOf`), even while the warm-up still fills it: the memo is safe on several threads (its
tables are concurrent dictionaries). It holds only the doorways' and the physics' answers, so it changes no route. A
leg that loaded the hub's cells before the warm-up made its memo keeps its own.

The part of a Town Network plan made round the NPCs standing there is not warmed: it needs their places, read when she
arrives. While the warm-up runs, it and the thinking thread may each take a processor: two threads below normal priority
at most. Lines: `the Town Network's rooms are worked out ahead ...`, and at its end
`the Town Network's rooms were worked out ahead walks= ms=`. A failure is logged as an error, and the legs work the rooms
out as before.

## 6. The loads

The autopilot's long loads (the spell table, the den's rooms, a next rung's dungeon rooms) each run on a new thread of
their own at below-normal priority (`Lifestone.Client.Scheduling.LowPriorityWork`).

The rating in play ([rating.md](rating.md), "In play") follows the same split. Each ground's map, a first build of 2.6 to
17.2 s, is a load on a thread of its own (`lifestone-rating map <ground>`), one at a time. Its tables once, and its sums
at each buff cycle, are jobs on the thinking thread that hold no decision (`ThinkingThread.Run`): they read her sheet as
built on the game thread, the dats and their own tables, and nothing a frame touches. The sums are handed over only
while the thread has no other work.

## 7. Not on the thread

These still run in the autopilot's own step: the fight's line-of-sight target picks, the fight tour's room-graph
distances, the level-up spend, and a fight leg's replans mid-walk. They read the physics world or the room graph inside
the fight's step and need their own split: `TODO(thinking-stage-2)`.

## 8. The lines it logs

- `the plan came back from the thinking thread` for each first plan, with `compute_ms`, `waited_ms` and `stood`;
- `the plan is on the thinking thread: the body stands until it is back` for a plan past the wait;
- `the raised start's check plan came back from the thinking thread` before a leg in a building's rooms;
- `autopilot: the decisions waited for the thinking thread; the frames went on` with the frames drawn meanwhile;
- `autopilot: a walk's plan was made on the thinking thread; the decisions went on` for the fight walk's pilot plans;
- `the Town Network's rooms were worked out ahead walks= of= ms=` early in a run;
- the `[play] long frame` line's `autopilot_ms`, which reads the autopilot's step only (a held frame's is near zero).

# The retail oracle

The retail oracle checks Lifestone's collision code against the original client's own code: it calls a function of the user's retail
`client/acclient.exe` (11.6096) and Lifestone's port of the same function on the same inputs, and compares the two results bit for bit.
The owner chose it on 2026-11-22 over driving the real client in a window: it is exact and it scales to thousands of samples a second.
`tools/retail-oracle/` is the tool. It is outside `Lifestone.slnx`, as `tools/ace-compare` is, because it runs only on a 32-bit .NET
runtime and reads the user's own client.

## What runs, and what never can

- **The client is mapped, never started.** `RetailImage` checks the file's SHA-256 against the pinned 11.6096 client, copies its sections into
  a fresh allocation in the oracle's own process, applies its base relocations (the client carries a `.reloc` table, so any base works), and
  binds its imports. Its entry point never runs. A verb calls named functions by their 11.6096 addresses
  (`cache/research/symbol_transplant_11.6096.tsv`).
- **Its start-up initialisers run.** The entry point hands the C runtime's `_initterm` two tables of static initialisers (C 0x00817CB8 to
  0x00817CBC, C++ 0x0080B000 to 0x00817CB4). The oracle runs both in their order, all but the four that `tools/retail-oracle/initialisers-skip.txt`
  names with the import each reaches (13,096 of 13,100; none touches collision). Physics constants are set there, not only tables: the block
  length 192 at 0x00845A74 is one, and a missing initialiser reads as zero. `--initialisers=hand` runs only the five the primitive verbs need.
- **The imports are an allow-list** (`ImportPolicy`). A function the collision code may need is bound to the system's own export: memory,
  locks, counters and string conversions from `kernel32.dll`, and the C runtime's maths, memory and string functions from the system's
  `msvcrt.dll` (the client's own `MSVCR70.dll` is not on this machine; the C functions keep the same ABI). The exit registrations
  (`__dllonexit`, `_onexit`, `atexit`) are inert stubs that return their argument. Every other import is a trap: a 16-byte stub that names
  the import and stops the process the moment it is called. That covers the registry (ADVAPI32), files, processes and libraries (the rest of
  KERNEL32), the network (WSOCK32), windows and graphics (USER32, GDI32, IMM32, COMCTL32), sound (DSOUND, WINMM, MSACM32), COM (ole32,
  OLEAUT32), SHELL32, RPCRT4, VERSION, MSVCP70 and zlib1. `map` lists the 94 imports bound to a real export.
- **The floating point is the client's.** The client sets the x87 FPU itself at start-up (`ClientMain::ConfigureFPU`, 11.4186 0x00401120):
  53-bit precision, round to nearest, projective infinity. The oracle sets the same before a verb runs and prints the control word
  before and after (`0x9001F`). `--fpu=24` runs at single precision instead. Whether the client's Direct3D set-up changes the
  precision later is not known yet: the pinned decompile holds no `CreateDevice` call. The question is open until the device flags are
  read.
- **The world is the client's own** (`World.cs`). Its data requests (`DBObj::Get` through `DBCache::s_pCache` 0x00837BAC, slot 0) are
  answered by the requested type's own allocator and unpacker (`Serialize`, vtable slot 7) on the dat bytes Lifestone reads; a land block also
  runs its `InitLoad` (slot 9). Drawing data (textures, surfaces, palettes, render meshes) is answered with nothing, and the cache reads as not
  run-time (`DBCache::IsRunTime`), so no render mesh is built. The type map is the client's own `MasterDBMap`, the region is 0x13000000
  (`CRegionDesc::current_region` 0x0084247C), and a `CObjectMaint` is installed. The landscape around a cell is the client's `LScape`:
  `update_block` (0x00506E00), `grab_visible_cells` (0x00505920) and `CEnvCell::flush_cells` (0x0052EB50), as `CellManager::ChangePosition`
  (0x00455AD0) runs them. `flush_cells` gives each cell in view its static objects.
- **Patches touch the oracle's copy only, never the file:** `CPhysicsPart::DetermineBasePal` (0x0050E750) keeps the default palette, and
  `CObjCell::add_static_to_global_lights` (0x0052BF60) returns at once (lights only draw; `Render::add_static_light` needs a renderer). A
  traced step adds entry hooks (`Hooks.cs`): the function's first whole instructions move to a stub that reads the registers, and the
  function runs on.
- **Nothing decompiled is in the repository.** The oracle calls the client's code where it lies. It holds no copy of it. Lifestone's ports
  stay re-expressions, cited by function name and address.

## Running it

It needs the 32-bit .NET 10.0.12 runtime: Microsoft's `dotnet-runtime-10.0.12-win-x86.zip`
(`https://builds.dotnet.microsoft.com/dotnet/Runtime/10.0.12/`), checked against Microsoft's SHA-512 from the 10.0 release metadata,
SHA-256 `77b1395ee0d7e1f543444f6d0b8b8e753361fd6d8749be11877a5cd712008e45`. It is unpacked per user, outside the checkout, and goes on no
`PATH`.

```powershell
# From a checkout, with the .NET environment of CLAUDE.md set (the 64-bit SDK builds it)
dotnet build tools\retail-oracle\RetailOracle.csproj -c Release --disable-build-servers -o cache\retail-oracle\bin
<32-bit runtime>\dotnet.exe cache\retail-oracle\bin\RetailOracle.dll map
<32-bit runtime>\dotnet.exe cache\retail-oracle\bin\RetailOracle.dll sweep --samples=200000 --seed=7
<32-bit runtime>\dotnet.exe cache\retail-oracle\bin\RetailOracle.dll steps --samples=1000 --heading=random --walk=10
```

Options: `--client=PATH` (default `<repo>\client\acclient.exe`), `--samples=N` (100,000; for `steps` the number of land blocks),
`--seed=N` (1), `--fpu=53|24` (53), `--initialisers=all|hand` (all), `--examples=N|all` (10 differences printed), `--cell=HEX` (the
world verbs' cell). Exit code 0 means every sample was the same bit for bit, 1 a difference, 2 a bad command line, 3 a fault in the client's
code (the crash handler names the address, the registers and what the oracle was doing). A trap ends the process and names the import.

## The verbs

`sweep` runs every differential verb below on the same options and prints a summary; `map` maps and binds the client and lists the real
imports. Every other verb calls retail functions (11.6096 addresses) and Lifestone's ports on the same inputs and compares every output bit for
bit: return value, out vectors, times.

### Primitives

| Verb | Retail function (11.6096) | Lifestone port | Inputs |
|---|---|---|---|
| `sphere-toc` | `CSphere::find_time_of_collision` (0x00537630), `double __stdcall (Vector3*, Vector3*, float)` | `PhysSphere.FindTimeOfCollision` | approaching, receding, grazing, overlapping, a movement about the epsilon, random |
| `which-side` | `Plane::which_side` (0x00444880), `int __thiscall (Plane*, Vector3*, float)` | `PlaneMath.WhichSide` | points on, near and off random planes, at four epsilons |
| `plane-toi` | `Plane::compute_time_of_intersection` (0x00539060) | `PlaneMath.ComputeTimeOfIntersection` | rays towards, away from, along and across level, upright, sloped and random planes |
| `set-height` | `Plane::set_height` (0x0052FD90) | `PlaneMath.SetHeight` | points on and near the planes |
| `snap-to-plane` | `Plane::snap_to_plane` (0x0050A720) | `PlaneMath.SnapToPlane` | random offsets |
| `intersect-box` | `Plane::intersect_box` (0x005AB220) | `PlaneMath.IntersectBox` | boxes across and beside the planes |
| `ray-from-offset` | `Ray::InitFromOffset` (0x0050DE00) | `Ray.FromOffset` | offsets below, about and above the epsilon |
| `bbox-adjust` | `BBox::AdjustBBox` (0x00534E90) | `BBox.AdjustBBox` | fresh and grown boxes, a NaN point |
| `normalize-small` | `AC1Legacy::Vector3::normalize_check_small` (0x004524A0) | `VectorMath.NormalizeCheckSmall` | tiny, unit-sized and long vectors |
| `sphere-intersects` | `CSphere::intersects` (0x005351E0) | `PhysSphere.Intersects` | touching, overlapping and apart |
| `sphere-collides` | `CSphere::collides_with_sphere` (0x00537720) | `PhysSphere.CollidesWithSphere` | displacements at, inside and beyond the radius sum |
| `sphere-ray` | `CSphere::sphere_intersects_ray` (0x005384E0) | `PhysSphere.SphereIntersectsRay` | rays at and past spheres |
| `cyl-collides` | `CCylSphere::collides_with_sphere` (0x0053B5E0) | `PhysCylSphere.CollidesWithSphere` | spheres about cylinders |
| `make-plane` | `CPolygon::make_plane` (0x00539110) | `PhysPolygon.MakePlane` | the polygons below |
| `point-in-poly2d` | `CPolygon::point_in_poly2D` (0x00538DA0) | `PhysPolygon.PointInPoly2D` | points at corners, on edges, inside and outside, each side |
| `point-in-polygon` | `CPolygon::point_in_polygon` (0x00539AD0) | `PhysPolygon.PointInPolygon` | points in the plane at corners, on edges, inside and outside |
| `polygon-hits-ray` | `CPolygon::polygon_hits_ray` (0x0053A320) | `PhysPolygon.PolygonHitsRay` | rays from either side to points of the polygon, each sides type |
| `polygon-hits-sphere` | `CPolygon::polygon_hits_sphere` (0x00539500) | `PhysPolygon.PolygonHitsSphere` | spheres (the player's 0.48 m and others) on, at and off the plane |
| `polygon-hits-sphere-slow` | `CPolygon::polygon_hits_sphere_slow_but_sure` (0x00539750) | `PhysPolygon.PolygonHitsSphereSlowButSure` | as above |
| `hits-sphere` | `CPolygon::hits_sphere` (0x0053A280) | `PhysPolygon.HitsSphere` | as above |
| `pos-hits-sphere` | `CPolygon::pos_hits_sphere` (0x0053A230) | `PhysPolygon.PosHitsSphere` | as above, moving into and along the polygon |
| `check-walkable` | `CPolygon::check_walkable` (0x00539BA0) | `PhysPolygon.CheckWalkable` | as above, up along z or random |
| `check-small-walkable` | `CPolygon::check_small_walkable` (0x00539DF0) | `PhysPolygon.CheckSmallWalkable` | as above |
| `find-crossed-edge` | `CPolygon::find_crossed_edge` (0x0053A040) | `PhysPolygon.FindCrossedEdge` | as above |
| `adjust-sphere-to-poly` | `CPolygon::adjust_sphere_to_poly` (0x00538EB0) | `PhysPolygon.AdjustSphereToPoly` | movements into, away from and along the plane |
| `adjust-to-placement-poly` | `CPolygon::adjust_to_placement_poly` (0x00539A20) | `PhysPolygon.AdjustToPlacementPoly` | every pair of the solid and check flags |

The polygons are as the dats hold them: level floors and ceilings, upright walls, slopes, any angle, and axis-aligned rectangles on quarter-metre
coordinates; three to eight corners, either winding, every sides type. Each polygon verb gives the client's `CPolygon` Lifestone's plane, so it
tests its own function only (`make-plane` tests the plane).

### Moves on a transition

The moves work on a transition's object, sphere path and collision record. Each sample builds the client's three structures in the oracle's
own memory and gives Lifestone's `Transition` the same state: a walking or falling body of one or two spheres, the check position up to 1.5 m
from the current one (sometimes across a landblock edge), the step's interpolation, step-down and walkable allowance, and contact planes level,
sloped or absent. After the call every field a move can write is compared: the global spheres and low point, the check position, the walk
interpolation and allowance, the collide flag and step-up normal, the backup check position, the cell-array flag, the contact plane (valid,
plane, water, cell), the collision and sliding normals, and the environment flag.

| Verb | Retail function (11.6096) | Lifestone port |
|---|---|---|
| `globals` | the floor z and landing z the moves read | `PhysicsGlobals.FloorZ`, `LandingZ` |
| `set-collision-normal`, `set-sliding-normal` | `COLLISIONINFO::set_collision_normal`, `set_sliding_normal` (0x0050AAD0, 0x0050AB30) | `CollisionInfo` |
| `validate-walkable` | `OBJECTINFO::validate_walkable` (0x0050DAE0) | `ObjectInfo.ValidateWalkable` |
| `sphere-step-down`, `sphere-land`, `sphere-collide-point` | `CSphere::step_sphere_down`, `land_on_sphere`, `collide_with_point` (0x00537A60, 0x005386E0, 0x00537F70) | `PhysSphere` |
| `sphere-slide`, `sphere-slide-normal`, `sphere-slide-check` | the three `CSphere::slide_sphere` (0x00537C80, 0x00538180, 0x00538750) | `PhysSphere.SlideSphere` |
| `cyl-step-down`, `cyl-normal`, `cyl-collide-point`, `cyl-slide`, `cyl-land` | `CCylSphere::step_sphere_down`, `normal_of_collision`, `collide_with_point`, `slide_sphere`, `land_on_cylinder` (0x0053B710, 0x0053B8B0, 0x0053BA10, 0x0053C000, 0x0053C130) | `PhysCylSphere` |
| `adjust-sphere-to-plane`, `walkable-hits-sphere` | `CPolygon::adjust_sphere_to_plane`, `walkable_hits_sphere` (0x00538F50, 0x0053A2A0) | `PhysPolygon` |

### Frames

| Verb | Retail function (11.6096) | Lifestone port |
|---|---|---|
| `frame-cache` | `Frame::cache` (0x00535B30), the matrix from the quaternion | `RetailFrame` |
| `frame-l2g`, `frame-g2l`, `frame-l2g-vec`, `frame-g2l-vec` | `Frame::localtoglobal`, `globaltolocal`, `localtoglobalvec`, `globaltolocalvec` (0x00452660, 0x004526C0, 0x00452530, 0x00452590) | `AcFrame` |
| `frame-l2g-retail` | `Frame::localtoglobal` | the scenery's `RetailFrame` |
| `frame-combine`, `frame-combine-scaled`, `frame-combine-animation` | the three `Frame::combine` (0x00512DE0 of two frames; 0x00519B00 of a frame, an `AFrame` and a scale; 0x00525D80 of a frame and an `AFrame`) | `AcFrame.Combine`, `CombineAnimation` |
| `frame-subtract1`, `frame-set-rotate` | `Frame::subtract1` (0x00536260), `Frame::set_rotate` (0x00535DC0) | `AcFrame.Subtract1`, `SetRotate` |
| `frame-grotate`, `frame-rotate` | `Frame::grotate` (0x005364E0), `Frame::rotate` (0x004525F0) | `AcFrame.GRotate`, `Rotate` |

### The world and BSP trees

- `gfxobj` unpacks every GfxObj with physics (1,258) with the client's own `CGfxObj::Serialize` and compares it with Lifestone's decode.
- `world-load` builds the client's landscape around `--cell` and counts what its own code made: land blocks, block infos, environment cells,
  scenery and statics. `make-object` makes one object with `CPhysicsObj::makeObject` (0x00514470).
- `bsp-point-solid`, `bsp-sphere-poly`, `bsp-sphere-solid`, `bsp-sphere-solid-poly`, `bsp-hits-walkable` and `bsp-find-walkable` query
  the client's own physics BSP of each of those models through each node's vtable (`BSPNODE` 0x007CA8B0, `BSPLEAF` 0x007CA964: slots 3, 1,
  2, 4, 7 and 6) against `PhysicsBspNode` on the same model. A hit polygon is compared by its id.

### Whole steps

`steps` runs the world walk's moves (`cache/world-walk/sw2-moves/results.jsonl`, from `src/Lifestone.WorldWalk/HardMoves.cs`): 9,861 moves on
598 land blocks, in the open, at landblock edges, on slopes, along walls and through doorways. Each move is placed and stepped twice:

- by Lifestone, an `OfflineWalker` on a `PhysicsWorld` of the 3 x 3 land blocks with retail's switches: `Place`, then `TryTransitionTo` the
  start plus the stride;
- by the client, in its own world: its own `CPhysicsObj` for the human setup, placed with `CPhysicsObj::enter_world` (0x00516E10) and stepped
  with `CPhysicsObj::transition` (0x005138C0) and `SetPositionInternal` (0x00515E30). Before the placement and after each step the view
  moves to the body's cell as `CellManager::ChangePosition` moves it (`ViewFrom`).

The placement, the start, the answer, the end and the ground flags (Contact and OnWalkable) are compared bit for bit. A differing move also
prints what each side's transition met. Options: `--heading=north|way|random` (the body faces north, the way it moves, or a heading of its
own move's seed), `--walk=N` (N more strides from where each side stands, the contact state carried, compared after each; a walk stops at
its first difference), `--stride=M` (1.4 m), `--view=all` (every environment cell of the block in view).

**Tracing a step.** `--trace=<cell>` traces every move that starts in that cell, its strides included. Lifestone's transition writes what each of
its functions is handed to `TransitionTrace.Sink`; entry hooks on the client's own functions print the same in the same words:
`find_transitional_position`, `find_placement_position`, `find_placement_pos`, `transitional_insert`, `validate_transition`, `step_up`,
`step_down`, `edge_slide`, `cliff_slide`, `check_walkable`, `insert_into_cell`, `check_other_cells`, `CEnvCell::find_env_collisions`,
`BSPTREE::find_collisions` (with the sphere in the tree's space) and the two normal setters (with their caller). The two traces compare line
by line; the first line that differs names the function to read.

### Lockstep

`lockstep-renald` plays a whole scene with Lifestone's walker, frame by frame, and hands every transition its body asks for
(`TransitionTrace.Requested`) to the client's own body too, from the position the client's body holds. A transition the client finds no
position for turns its body only (`CPhysicsObj::set_frame` 0x00514B90), as `UpdateObjectInternal` does. After each frame the two bodies are
compared bit for bit. The motion is Lifestone's; the collision is each side's. The scene is `RenaldCounterStepDatTests`'s: ACE's walk-to-use
MoveTo toward Renald the Elder in Holtburg, 3 s at 60 frames a second. `--trace=<frame>` traces one frame, `--trace=0xFFFF` prints every
frame's position.

`lockstep-hubs` and `lockstep-rooms` walk whole legs with each side's own motion. Lifestone's route walker (`NavRunner`) drives the player
through its controller, as a live walk does. Every call the controller makes into the body is reported (`PlayerMovementController.BodyCommands`:
`DoMotion` and `StopMotion` with their parameters, `StopCompletely`, `cancel_moveto`, `StopInterpolating`, `set_hold_run`, `charge_jump` and
`jump`) and handed to the client's own body: a call made before Lifestone's physics step of a frame at once, one made after it once the
client's step of that frame has run. The parameters are copied into the client's own `MovementParameters` (flags +0x4, distance +0x8,
minimum distance +0xC, desired heading +0x10, speed +0x14, fail distance +0x18, walk-run threshold +0x1C, context +0x20, hold key +0x24,
action stamp +0x28). Each body then moves itself, and the two are compared after every frame and by each call's answer.

- `lockstep-hubs`: the walk bench's 40 hub legs (`WalkBenchDatTests`: the Town Network's arrival to and from its eleven portal rooms, the
  Facility Hub's to and from nine rooms), each from its room's frame, with the live runner's options (predictive steering, outdoors too),
  until done or 120 s.
- `lockstep-rooms`: the world walk's room legs (its `rooms` verb) on `tools/walk-bench.ps1`'s 77 landblocks (`--samples` of them): every two
  rooms a passable doorway joins and every two buildings' doors that face each other, from where `RoomStanding.Stand` stands her, with the
  ordinary steering, until done or 30 s plus a second a metre. One walker and one client body walk a landblock's legs in turn, each leg placed
  fresh on both; a leg that parts them ends its landblock.

`--sample=<n>` runs leg n alone; `--trace=<frame>` traces that frame's transitions on both sides.

### Motion

The motion verbs let each body move itself. Lifestone's walker and the client's own body start from the same spot and heading, take the same
commands at the same frames and are compared every frame, 60 a second:

- the client's body has the human motion table (`CPhysicsObj::SetMotionTableID` 0x00513280, which makes its movement manager and motion
  interpreter), takes `CPhysicsObj::DoMotion` (0x00510AF0) and `StopMotion` (0x00510BA0) with the client's own `MovementParameters`
  (constructor 0x00524F80), holds the run key through `CMotionInterp::set_hold_run` (0x00529780), jumps through `CMotionInterp::jump`
  (0x00529390), and reads the server's movement through `CPhysicsObj::unpack_movement` (0x00512B10) from the bytes the server writes;
- its clock is PhysicsTimer's current time (the double at 0x008379A8), set every frame, and `CPhysicsObj::update_object` (0x00516810) runs on
  the frames Lifestone's 30 Hz gate passes (`PhysicsWorld.UseTime`), as `CPhysics::UseTime` runs it;
- its weenie (`CPhysicsObj`+0x12C; ACCWeenieObject's vtable 0x007E4F70) is a stub that answers as `OfflinePlayerWeenie`: a player, the player
  and a creature, no player killer, not impenetrable, not a hook, storage or corpse, its run rate (slot 13), `DoCollision` handled
  (slots 19 to 21; 20 and `DoCollisionEnd`, 22, are CWeenieObject's own, 0x0052CDD0 and 0x00509420). The jump slots (12 `InqJumpVelocity`, 15 `CanJump`, 16 `JumpStaminaCost`) call `OfflinePlayerWeenie` itself. It bypasses housing barriers
  (slot 18), as Lifestone's cells admit everyone (`TODO(physics)` housing barriers): the oracle's world holds no house objects. Every other
  slot is a trap that names it.

Each scene starts from the world walk's open-ground starts (its slope and landblock-edge moves, two a block, `--samples` blocks) facing
their way. A scene with a target stands a person there in both worlds: a human body with no weenie and no motion table, each placed by its
own `enter_world` and the two placements compared. The client finds it, and it finds her to report to, through `CPhysicsObj::GetObjectA`
(0x0050FF60) and the object maintainer `ClientWorld.Install` makes: both bodies go into its object table (0x00508810) for the scene and are
taken out after.

| Verb | What both bodies do |
|---|---|
| `motion-walk`, `motion-run` | walk forward; run forward (the run key held) |
| `motion-turn` | a standing turn right |
| `motion-run-turn` | run, then turn left from frame 30 |
| `motion-run-stop` | run, then stop at frame 60: the coast |
| `motion-back-side` | walk backwards, then a side step right from frame 40 |
| `motion-moveto` | the server's MoveToPosition 10 m away at 60 degrees right, run past 1 m |
| `motion-moveto-walk` | a MoveToPosition 3 m away at 40 degrees left, with the default parameters: a walk |
| `motion-moveto-use` | a MoveToPosition 8 m away at 120 degrees right with ACE's walk-to-use parameters (`Player.MoveTo`): charge, fail-walk, a final heading 90 degrees right of the start, sticky and move-away, speed 1.5, fail distance 15 m |
| `motion-moveto-object` | the server's MoveToObject to a person 8 m away at 60 degrees right, with ACE's `Creature.MoveToObject` (within 0.6 m, charging from 7.5 m) |
| `motion-moveto-object-walk` | a MoveToObject to a person 4 m away at 30 degrees left: inside 7.5 m, so no charge |
| `motion-moveto-object-use` | a MoveToObject to a person 6 m away at 100 degrees right with ACE's walk-to-use parameters (`Player.MoveTo`), sticky once there |
| `motion-turnto-object` | the server's TurnToObject (ACE's `Creature.TurnToObject`) to a person 5 m away at 150 degrees right |
| `motion-turnto-heading` | the server's TurnToHeading to 135 degrees right of her facing |
| `motion-jump`, `motion-walk-jump`, `motion-run-jump` | a standing jump at a full bar; a walking jump at a fifth; a running jump at half |
| `motion-long-jump`, `motion-long-jump-walk`, `motion-long-jump-side` | standing long jumps (`CMotionInterp::charge_jump`, 0x00528DD0): the jump key down while she stands, then running forward, walking forward or stepping right through the charge, then the jump |

The cast scenes (`Cast.cs`) give both bodies ACE's cast as the server sends it, from the Magic stance's change on (ACE's non-PK
`Player.CreatePlayerSpell`, laid out by `CastGesturePlanner` at 60 frames a second): one wind-up per scarab and the talisman's gesture at
`CastGesturePlanner.CastSpeed` with turn speed 2.25 (`EnqueueMotionMagic`), then Ready at speed 1 in the tick of the spell's effects
(`FinishCast`). The next cast of a chain may be asked once ACE frees her, `CastGesturePlanner.RecoilSeconds` after the effect, or at once
after a fizzle, whose WeenieError ends the cast for the client; ACE starts a cast asked while it is still busy at the recoil's end
(`HandleCastQueue`). Every frame compares the playing animation node and its frame number on the two sides (the client's `CSequence`,
read through the layouts below), and the `SelfMotionMirror` the automation waits on against Lifestone's body: node and frame in a scene of
server motions alone, the links left in every scene. The `-wait` scenes hold each cast as the automation does (session.md section 214):
until her body has no link left and ACE's Ready for her last cast has come. They check that every spell lands where a lone cast from rest
does: her body's links left at the effect within two world steps of a lone cast's (the 30 Hz gate moves the wind-up's start and the
effect's frame by up to one each). Every scene prints each effect's node and frame beside the lone cast's. The `-links-wait` scenes hold
each cast on the mirror's links alone, without the Ready.

The client's side sets `last_move_was_autonomous` (`CPhysicsObj`+0xCC, the field `movement_is_autonomous`, 0x0050F600, reads) to 0 before
each server movement, as `CPhysics::SetObjectMovement` does: the scenes call `unpack_movement` directly, and after her own `DoMotion` the
client would otherwise play her raw state instead of the server's.

| Verb | The cast |
|---|---|
| `cast-flame-bolt`, `cast-portal-recall`, `cast-heal-self`, `cast-strength-self` | one Flame Bolt VI (85), Portal Recall (2645), Heal Self II (1157) or Strength Self I (2) from rest |
| `cast-heal-self-x4`, `cast-flame-bolt-x4`, `cast-other-buff-x4` | four in a row, each sent the frame ACE frees her (the last an other-target buff, 2108) |
| `cast-after-stance` | a Flame Bolt sent 2 frames after the change to the Magic stance |
| `cast-heal-self-x4-wait`, `cast-flame-bolt-x4-wait`, `cast-other-buff-x4-wait`, `cast-after-stance-wait` | the same with the automation's wait for her hands (two casts after the stance) |
| `cast-live-spells` | each spell she casts at level 13 alone from rest: Heal Self III (1158), Stamina to Mana Self II (1677), Revitalize Self II (1178), Flame Bolt III (82), Flame Volley III (143), Drain Health Other I (1237), Drain Stamina Other I (1249) |
| `cast-live-chain`, `cast-live-chain-wait` | the live run's self chain (Heal Self III twice, Stamina to Mana Self II, Revitalize Self II twice, Flame Bolt III), each sent the frame ACE frees her, and with the wait |
| `cast-live-chain-after-walk-links-wait`, `cast-live-chain-after-walk-wait` | the same chain after her own walk in the Magic stance, stopped 7 frames before the first cast |
| `cast-flame-bolt-turns-links-wait`, `cast-flame-bolt-turns-wait` | four Flame Bolt III, each at the other of two people 80 degrees apart: ACE's TurnToObject, then the gestures after its rotate delay |
| `cast-fizzle-retries-links-wait`, `cast-fizzle-retries-wait` | four Bludgeon Bane IV (1514), the first two fizzling, each retry asked at the fizzle with ACE's Ready one frame behind it |

`--sample=<n>` runs one start only; `--trace=<frame>` traces that frame's transitions on both sides and the client's MoveToManager calls,
and `--trace=0xFFFF` prints every frame: both positions and velocities, and both MoveTo states.

## Layouts

The client's structures, read from its 11.6096 machine code and proved by the agreement of every verb that passes them:

| Structure | Bytes | Fields (offset) | Read from |
|---|---|---|---|
| `Vector3` | 12 | x, y, z | every verb |
| `Plane` | 16 | normal (0), d (12) | `which_side` |
| `CSphere` | 16 | centre (0), radius (12) | `sphere_intersects_ray` 0x005384E0 |
| `CCylSphere` | 20 | low point (0), height (12), radius (16) | the constructor 0x0053B640 and the packer 0x0053B660 |
| `Ray` | 28 | point (0), direction (12), length (24) | `Ray::InitFromOffset` 0x0050DE00 |
| `BBox` | 24 | min (0), max (12) | `BBox::AdjustBBox` 0x00534E90 |
| `CPolygon` | 48 | vertex pointers (0), vertex ids (4), screen (8), poly id (12, 16-bit), corner count (14, byte), stippling (15), sides type (16), the two UV index arrays (20, 24), the two surfaces (28, 30, 16-bit), plane (32) | `CPolygon::CPolygon` 0x005390E0, `point_in_polygon` 0x00539AD0, `polygon_hits_ray` 0x0053A320 |
| `CVertex` | (more) | its position is its first 12 bytes | `point_in_polygon` |
| `Frame` | 64 | quaternion w, x, y, z (0), the cached matrix (16: column by column, each the image of a local axis), origin (52) | `SPHEREPATH::SPHEREPATH` 0x0050CF50, `Frame::cache` 0x00535B30 |
| `AFrame` | 28 | origin (0), quaternion w, x, y, z (12) | `Frame::combine` 0x00519B00 |
| `Position` | 72 | vtable (0), cell (4), frame (8) | the same |
| `OBJECTINFO` | 32 | object (0), state (4), scale (8), step-up height (12), step-down height (16), ethereal (20), step down (24) | `OBJECTINFO::init` 0x0050DA00 |
| `COLLISIONINFO` | 0x84 | last known plane valid (0) and plane (4), contact plane valid (0x18), plane (0x1C), cell (0x2C), water (0x34), sliding normal valid (0x38) and normal (0x3C), collision normal valid (0x48) and normal (0x4C), the last object collided with (0x78), collided with environment (0x7C), frames stationary (0x80) | `COLLISIONINFO::init` 0x0050A830 and its setters 0x0050A850, 0x0050AAD0, 0x0050AB30 |
| `SPHEREPATH` | 0x250 | sphere count (0); pointers to the local (4), global (0x14), local-space (0x24) spheres and the local-space (0x34) and global (0x38) current centres; global low point (0x18); local-space position (0x3C); local-space z (0x84); begin position pointer (0x94); current position (0xA0); step up (0xF4) and its normal (0xF8); collide (0x104); check cell (0x108) and position (0x10C, origin 0x148); step down (0x158); backup cell (0x160) and check position (0x164); walkable allowance (0x1B8), walk interpolation (0x1BC), step-down amount (0x1C0); walkable check position (0x1C4), walkable (0x1D4), walkable up (0x1DC), walkable position (0x1E8); check walkable (0x1D8); cell array valid (0x234) | the constructor 0x0050CF50, `init` 0x0050CE00, `set_collide` 0x005385E0, `add_offset_to_check_pos` 0x0050A7E0, `precipice_slide` 0x0050D750, `BSPTREE::step_sphere_down` 0x0053AF70 |
| `CTransition` | (more) | `OBJECTINFO` (0), `SPHEREPATH` (0x20), `COLLISIONINFO` (0x270), `CELLARRAY` (0x2F4) | the constructor 0x0050B3F0 |
| `CPhysicsObj` | 0x178 | part array (0x10), position (0x48: cell 0x4C, frame 0x50, origin 0x84), state (0xA8), transient state (0xAC: Contact 1, OnWalkable 2) | `set_frame` 0x00514B90, `on_ground` 0x00528730 |
| `CPartArray` | (more) | its `CSequence` (0x8) | `CPartArray::Update` 0x005188E0; the part array is `CPhysicsObj`+0x10 (`UpdatePartsInternal` 0x00510140) |
| `CSequence` | (more) | frame number (0x30, a double), the playing node (0x38) | `CSequence::update` 0x00526780 |
| `AnimSequenceNode` | (more) | its `CAnimation` (0xC), framerate (0x10), low frame (0x14), high frame (0x18) | the constructor 0x00526930, `get_starting_frame` 0x00526880, `set_animation_id` 0x00526960 |
| `CAnimation` | (more) | frame count (0x48) | `set_animation_id` 0x00526960 |
| `CLandBlock` | (more) | side cell count (0x48), block info (0x100), static object count (0x104) and array (0x108) | `CLandBlock::init_static_objs` 0x00531780 |
| `CEnvCell` | 0x148 | land block (0xF0); seen outside (0xE8); vtable slot 39 `init_static_objects` (0x0052CF60) | `CEnvCell::grab_visible` 0x0052ECA0, `CellManager::ChangePosition` 0x00455AD0 |

The offsets and the order of each function's x87 operations were read with a small disassembler kept outside the repository
(`cache/retail-oracle/tools/dis.py`): it prints the client's own machine code and nothing decompiled.

## What the client computes

The physics was ported from ACE's C#, which computes in single precision. The client's x87 code keeps 53-bit values on the FPU's stack and
rounds to a float only where it stores one, and it sums in its own order. Every port the oracle checks now follows the client. These are the
rules that are not obvious from the decompile, by where they live:

- **Primitives.** The polygon tests store the edge's x and y as floats and keep its z; the point test stores the first two components of
  `N x edge` and the sphere tests keep them; the contact point and the projected radius are floats; `adjust_sphere_to_poly` stores the start
  distance, whose sign gives the contact distance's. `CSphere::intersects` tests the squared distance less the squared radius sum against
  `F_EPSILON` (0.0002), so touching spheres intersect (ACE deviation 31). `Vector3::operator/=` (0x00451AE0) multiplies by one reciprocal.
- **Leaf moves.** `step_sphere_down` squares the widened radius sum as the unrounded value times its own stored float; `collide_with_point`
  and the slides take the movement's x and y from unrounded differences and its z from a stored one.
- **Frames.** `Frame::cache` builds the matrix at 53 bits and stores each entry; a quarter turn keeps `1 - 2x² - 2z²` as 5.96e-8, not 0.
  There are three orders of a vector's turn, and each caller has its own: `Frame::localtoglobalvec` sums the z, x and y terms (the BSP's
  step up and slide, `precipice_slide`); `Position::localtoglobalvec` (0x00456340) and `Position::localtoglobal` (0x004562A0) sum y and x
  then z (`find_collisions`, `placement_insert`, `collide_with_pt`, `CCylSphere::step_sphere_up`, `Position::localtolocal`); and
  `BSPTREE::step_sphere_down` and `Plane::localtoglobal` (0x005AB150) turn inline, summing z, y, x. The three `combine` products differ only
  in their x sum. `set_rotate` scales by `1 / sqrt(w² + x² + y² + z²)` at 53 bits and keeps the old orientation when the result fails
  `Frame::IsValid` (a NaN, or a squared length more than 5 `F_EPSILON` from 1). `grotate` stores `1/|w|` and `cos(|w|/2)` as floats and keeps
  the turn's z unrounded.
- **Transitions.** `adjust_offset` sums its dots z, y, x, stores the contact plane's dot as a float, and of each part removed along a normal
  stores only some products (the slide's y and z, the plane's z). `cliff_slide` builds the planes' cross product unrounded and turns it with
  products by 0 (so a zero's sign follows them). `cliff_slide` and `precipice_slide` take the move's x as a float and its y unrounded.
- **Placing objects.** `CPhysicsObj::set_frame` keeps a valid stored frame as it is; `CPartArray::UpdateParts` (0x00519C20) places each part
  with the scaled `combine`, so a part's orientation is renormalised by `set_rotate` and its scaled origin kept unrounded. A building's one
  part is its frame combined with an identity placement.
- **Cells.** An environment cell has its static objects only once `flush_cells` has run after it came into view; the client runs it from
  `CellManager::ChangePosition` each time the viewer's cell changes.
- **Motion.** `CSequence::apply_physics` (0x005256B0) keeps the signed quantum unrounded and stores the rotation vector before
  `Frame::rotate`. `Position::heading` (0x005AA5D0) and `Frame::set_vector_heading` (0x00536AF0) normalise their vector as
  `Vector3::normalize_check_small` (0x004524A0) does, one reciprocal and float components, before the arctangent. `Frame::set_heading`
  (0x00536B80) multiplies by the double pi/180 at 0x0079C6B0, and `euler_set_rotate` (0x00536930) keeps sin(z/2) in its register while it
  stores the other half-angle terms and each product. `CPhysicsObj::UpdatePhysicsInternal` (0x005111D0) sums the squared speed x, y, z and
  stores it; its x move adds a stored half-acceleration term to `q·vx` and is stored, its y move stays unrounded until the origin's add, and
  its z move adds an unrounded half-acceleration term to a stored `q·vz`; each velocity component becomes `q·a + v`, with `q·az` stored
  first. `calc_friction` (0x0050F940) and the bounce in `handle_all_collisions` (0x005153E0) take the velocity's dot with the plane at 53
  bits; the bounce adds its x part from the register and stores its y and z parts first. `MoveToManager::_DoMotion` and `_StopMotion`
  (0x00529C20, 0x00529C90) hand `adjust_motion` the address of the caller's own speed, so the adjusted speed compounds over a handler's
  calls (a steering turn, then the stop of the forward command).
- **Headings and offsets.** `Frame::get_heading` (0x005364A0, through `CPhysicsObj::get_heading` 0x00512010), `Position::heading`
  (0x005AA5D0) and `Position::cylinder_distance_no_z` (0x005AA960) return their value on the FPU stack. A caller that stores it first works on
  the float; one that adds or subtracts first works on the unrounded value. The MoveTo manager's callers each store one of the two headings
  they subtract and take the other unrounded: `MoveToPosition` (0x0052AEA2) and `BeginMoveForward` (0x0052A63F) store her own,
  `MoveToObject_Internal` (0x0052B065) the target's; each stores the difference, makes it 0 when the unrounded one is within 0.0002 and adds
  360 to the stored one. The steering in `HandleMoveToPosition` (0x0052AA5E) keeps the turn unrounded through its tests against 20, 340 and
  180 degrees; `TurnToObject_Internal` (0x0052B198) adds the stored sought heading to the unrounded heading to the target before the `fmod`.
  `StickyManager::adjust_offset` (0x00556050) subtracts 0.3 from the unrounded gap, normalises its step as `normalize_check_small`, and
  subtracts her unrounded heading from the stored heading to the target. `Position::get_offset` (0x0050AA30) adds the block offset to the
  target's origin, keeps the x sum unrounded and stores the y and z sums before it subtracts: across a landblock edge the order shows.

## The goal

The owner's goal (2026-11-22): Lifestone's client, the retail client and the pathfinder use one and the same collision. The pathfinder then
pilots her straight to the exact spot she should reach, at full run speed, with no corrections on the way. Three layers, each proved
before the next:

1. **The client is retail.** This oracle sweeps the physics, function by function and then whole steps, and also the motion model: run rate,
   turn rates, the speed's ramp and the stop's coast.
2. **The planner decides with that physics.** Every route segment it accepts is a simulated step of her real body, in a ghost world that holds
   the server objects as the player's physics does. The grid stays as the search's hint only. Its rules (the decal and overhead bands, tiny
   statics, flat tops as steps, the inflated discs) no longer decide what is walkable.
3. **The walker replays the plan.** The plan is a key schedule on the client's own physics steps (1/30 s at most). At each step the walker
   checks the predicted state against the live one. It simulates again only when something moving (a monster, a walking NPC, a door) or
   the server changes the world. Those cannot be planned in advance, and they are the only corrections left.

Layer 1 is this document. Layers 2 and 3 are the ghost of her body (docs/physics.md section 17) and the ghost pilot (docs/wayfinding.md,
"The ghost pilot"), with what they measure and what they leave.

## Next

Each step adds verbs and fixes what they find. Nothing is fixed to retail without the oracle's agreement afterwards.

1. **The functions no step has reached yet**, each with its own verb: the rest of `BSPTREE::find_collisions` and `collide_with_pt`,
   `step_sphere_up` and the two `intersects_sphere`, `SPHEREPATH::cache_localspace_sphere` and `check_walkables`, and `check_walkable`'s
   arithmetic, which still computes in single precision though its answers agree.

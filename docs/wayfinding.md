# Wayfinding (M4 polish item P5a)

The wayfinder is how a character walks a planned route over the world's real collision: an A* over a per-landblock
navigation map, a room graph for the buildings, a runner that presses the movement keys through `IActionApi.Move`, and a
streamer that keeps the collision and the map loaded ahead of the body. It is Lifestone's own design, not retail's: retail
has no such layer. The scripted walks (`RoutePlay` and the other scripted walks) use `RouteDriver`, which is kept for them; since M5 item 2 the fight's walks and the journeys' den walk run on `NavRunner` over the ground's room graph (docs/session.md, section 52). The principle is **the map proposes,
the physics confirms.** The planner works on a tile that was built from the collision, so a route is what the map says is
open; before any movement key is pressed the route is checked against the collision (`RouteConfirmer`), and while the body
walks the runner watches where it actually is.

The OpenAC navigation assessment (docs/research/openac-navigation-assessment.md) read OpenAC's navigation files at a pinned commit, for their ideas (clearance, a recovery ladder, defined arrival, the player's keys win). The wayfinder's slices were not given that code, and Lifestone's code ported none of it.

Code: `src/Lifestone.Client/Movement/Wayfinding/` (the tile, the planner, the room graph, the runner, the confirmer, the
streamer) and `src/Lifestone.Client/Movement/Routes/CellRoutePlanner.cs` (the doorway test the room graph shares).
Physics notes: `docs/physics.md` section 16. The keys' binding: `docs/session.md` section 40.

## The tile

`NavTile`: one per landblock, 192 x 192 nodes at 1 m; node (x, y) is centred at landblock-local (x + 0.5, y + 0.5). Per
node: z, flags (Blocked, Slope, Water, Static, Building, DoorwayLane, SteepEdge, shadow), `SlopeCost`, clearance and an owner index,
stored as struct-of-arrays (about 9 bytes a node). `NavTileBuilder.Build(block, options)` is pure and thread-safe (it runs
on a `WorkerPool` worker) and reads only the immutable `LandblockCollision`.

- **Ground.** z is the terrain polygon's plane under the node centre (`PhysLandCell.FindTerrainPoly`, retail
  `CLandCell::find_terrain_poly` 11.6096 0x00533A30, as `RouteLibrary.TryStand` reads it). A node under
  `PhysicsGlobals.FloorZ` (0.664) is Blocked with `SlopeCost` 255. Slope flag from FloorZ to 0.85, with `SlopeCost` falling
  linearly from 255 to 0 in the normal's z (0.85 is Lifestone's own, not retail's). A node with no terrain polygon is
  Blocked and counted; a landblock with no land block record is blocked throughout.
- **Beside steep land.** An open node within 1 m of a too-steep land triangle, a neighbour landblock's included, takes
  `SlopeCost` 255 (`NavBuildOptions.SteepLandKeepOff`, counted `beside_steep=`), and one whose square overlaps such a
  triangle (16 points a quarter metre apart) is flagged SteepEdge (counted `steep_edge=`). Where land triangles meet at a
  corner, a sliver of a steep one can cut into ground the node centres call walkable, and the body wedges against it: it
  cannot step down onto a too-steep triangle however thin. Both are costs, never blocks, so no passage closes and the world
  routes stay valid. Lifestone's own (the world walk's land seams, `docs/milestones/world-walk.md`).
- **Water.** The land cell's `WaterType` (24 m resolution): any water corner flags the whole cell's nodes Water. Water is costed in a partly flooded landblock, never blocked there (retail sinks the body 0.9, 0.45 or 0.1 m, `CalcWaterDepth`, and walks on). A landblock entirely under water is a wall: retail's `CLandCell::find_env_collisions` (11.6096 0x00533C60) collides every body but the camera and missiles, so `NavTileBuilder` (`StampSea`) blocks all its nodes, and the nodes of a neighbouring tile within the body's reach (0.58 m) of it when the neighbour is given (`NavBuildOptions.Neighbours`); the streamer rebuilds those tiles when a sea landblock attaches. The island walks (`IslandRunDatTests`) wade up to 1,083 m through partly flooded landblocks, confirmed by the physics.
- **Statics.** Shapes are taken in retail's order (`CPhysicsObj::FindObjCollisions` 11.6096 0x0050FB20): the physics BSP
  parts' bounding boxes (an oriented rectangle when a part is only turned about the vertical), else cylinder-spheres, else
  spheres. Each is inflated by the body radius 0.48 plus a margin 0.1, so 0.58 m, with rounded corners. A static's top is walkable only as a step: a flat top (a cylinder-sphere's, or a box turned about the vertical only) within the step-up of the ground at a node does not block it, as the body walks up onto it (retail CCylSphere::step_sphere_up, 11.6096 0x0053C070; M6 4 f3: the 0.26 m dais 0x020019E3 under Holtburg's Portal to Town Network was stamped a wall, so no walk reached the portal). Any other static (a sphere, a tilted part, a top over the step-up) still blocks, a named conservatism; the physics confirmation decides. The build line counts the nodes left open (`stepped_nodes=`). Not blocking: a top within 0.05 m of the ground at the node (a decal), an
  underside 2.0 m or more above it (overhead). Skipped and counted: EnvCell statics (the room graph owns them), statics
  wholly below the ground, tiny ones (footprint under 0.3 m and lower than the 0.6 m step-up), and statics no node reaches. A tilted part (one not turned only about the vertical) with physics polygons is asked node by node instead of by its box: spheres of 0.58 m spanning the walking band (0.05 to 2.0 m over the ground), placed against the part's own BSP as retail places a body (`PhysPart.PlacementCollides`: the placement test of `BSPTREE::find_collisions`, 11.6096 0x0053B1A0, with `BSPNODE::sphere_intersects_solid` 0x0053D850 and the centre check), so a rock's overhang above the band and the space between an arch's legs stay open and its inside is blocked. The island's rock arches (0x020007D9) stamp 9 to 14 nodes each where their tilted world box stamped 234 to 600, and the four portals they frame are reachable at 4 m (M6 4 w5).
- **Neighbours' shadows.** `NavBuildOptions.Neighbours`: the streamer passes the attached neighbours and each one's
  foreign shadows that fall inside this landblock are stamped as obstacles.
- **Neighbours' statics reaching over.** A neighbour's outdoor static whose solid, inflated 0.58 m, reaches over the border
  is stamped too, even with no foreign shadow here: the physics lists a shadow only where the static's own sphere enters a
  cell, but the body's sphere reaches the neighbour's cell before its centre does. Statics standing more than 40 m past the
  border are not looked at (`NeighbourStaticReach`), and the stamp clips to this tile, so only the strip within the body's
  reach of the border marks (`reach_over=` in the build line). The world walk found it: a static of 0x521A's reaching 0.07 m
  into 0x5219 stopped every walk heading north there while 0x5219's nodes were open.
- **Buildings.** The footprint is the union of the shell's collision polygons projected on the ground, roofs and eaves
  included, inflated 0.58 m. The bounding box is used only when the shell has no polygons (counted `by_bounds`). Reason:
  Holtburg building 6 (Renald's shop) has a 20 x 18 m bounding box round a footprint a third of that, and with the box
  both doorway lanes were islands. A node the projection blocked, and nothing before it, is opened again where the body stands clear of the shell's own physics (the body's spheres over the walking band placed against the shell, as a tilted static's, `BodyCollides`) and its middle is in none of the building's rooms (M6 4 w6a): a roofed passage through a gatehouse is walkable (Fort Tethana's gate, 0x2581 x 165 to 182, y 83 and 84), the inside of a closed building stays the room graph's. Counted `open_nodes=` (0x2581 706, Holtburg 0xA9B4 236).
- **Doorway lanes.** For each building portal, the entry EnvCell's outside portal polygon (`PhysCellPortal.Vertices`) must
- **Doorway lean (M6 5 W).** A doorway is walked when its normal leans no more than the buildings' doorway lean, 0.3 (`NavBuildOptions.DoorwayLean`, `RoomGraph.BuildingDoorwayLean`, the den's lean), for the buildings and the tile lanes alike; the upright rule's 0.1 was the M6 4 value. The dungeon-entrance caves on the land lean their mouths (environment 0x0D0003F2: the Cave of Alabree's 0xA7B30104, normal Z 0.24; 0x0D0003F4: Holtburg's 0xA9B4017F, 0x0184 and 0x0189, and Shoushi's three, 0.22 to 0.23), so under 0.1 no lane was cut. Holtburg 0xA9B4 now has 19 lanes (the door of 0xA9B40170, normal Z 0.10, joins); its three cave mouths fit but cut no lane on this build (not diagnosed: not on a walk). A scan of the dats' 1,501 landblocks with buildings found 1,232 outside and 1,663 inside portals that lean 0.1 to 0.3 and fit, in 742 landblocks, almost all cave-mouth environments (0x0D0004EC 570, 0x0D000191 528, 0x0D0003F2 276, 0x0D000196 260, 0x0D0004C7 257, 0x0D0003F4 252).
  pass a standing human as `CellRoutePlanner.IsWalkable` probes it (upright within 0.1 of the vertical; 0.2 m and 1.8 m up
  the centre; 1 m up half a body width either side). A passing portal gets a 1.5 m strip from the sill, 2.5 m out along the
  outside direction, sampled every 0.25 m; its nodes lose Blocked, Static and Building (a steep-terrain block stays) and
  gain DoorwayLane. A lane is also cut only when the sill steps down to the ground along the lane's line over the shell's floors (`LaneClimbs`, M6 4 w6a: from the sill outward every 0.25 m the floor under the line is the terrain or a walkable polygon of the shell, the body keeps to the floor nearest its last height within the 0.6 m step-up, and the lane passes once the terrain is within a step within 8 m of the sill; a balcony door over a street gets none, counted `above_ground=`; a door the straight rule refuses keeps a lane when a walk turns aside down to the ground (`LaneStairs`, M6 7 A): a shortest-path search on 0.25 m squares over the floors from just past the sill to the terrain. The floors are the up-facing walkable polygons (normal z at least `PhysicsGlobals.FloorZ`) of the shell and of the outdoor physics-BSP statics within 24 m (`LaneStairReach`) of it, since the stairs are often not the shell's. A square counts when the floor is within the 0.6 m step-up of the last height, there is floor under the body's 0.48 m radius on all four sides (so the walk keeps off a brink and to a flight's middle), and the body's two spheres over the step-up clear those solids. The step off a floor onto the terrain costs 20 squares a metre of step, so the walk leaves a flight by its foot, not its side. The corners are pulled straight, and the lane carries the walk as `NavDoorwayLane.Climb` (outer end on the ground first, a point about every metre, at the floors' heights); `LanePoints` walks it. Only the 1.5 m strip on the ground past the foot, up to 2.5 m, is cut into the tile; the raised part has no nodes, because the tile is the ground. Counted `lanes=N(by_stairs=M)`. A door whose steps run straight along the lane's line but meet the ground past the 2.5 m strip (the world walk's W8: a hut 2 m up on a deck, 77 doors over the dats, Holtburg's 0xA9B40179 among them) is walked the same way, down its floors (`raised_line=`): the straight strip had ended on the deck among the deck's blocked nodes, its points at the ground's height under the body, so no walk joined it and a walk out stood still under its next point. A true balcony has no such walk and is counted `above_ground=` as before. Named limits: a static with no physics BSP (a chair on a deck) is not looked at, and the stairs must lie in the door's landblock; the confirmer refuses a walk through either. A goal back through the same door from a start on the stairs goes down and up again. Lifestone's own rule; no retail planner exists; the physics confirms as before. The 145 lanes this adds over the dats are in session.md section 94. Holtburg 0xA9B4: 20 lanes since the world walk's head-room fix (by_stairs 1, 0xA9B40179); 25 portals are impassable (horizontal hatches, narrow doors, skylights) and skipped, 5 more are above the ground; 0xA9B3's balcony doors 0xA9B30106 and 0xA9B30110 have none.
- **The Refuge's huts (M6 7 A).** Building model 0x01000D67 stands on a deck 18 by 24 m at z 63.60, over ground at 58.00. The two rooms face each other across a covered walk 6 m wide, and the doors (sills 63.60) open onto that walk, so the straight lane runs 6 m to the opposite door and stops. The stairs are five statics 0x02000300 (1.5 m wide, normal z 0.78, 0.8 m rise a metre) leaving the walk at its open end, at right angles to both doors. All six doors get a `Climb` of about 13 m (12.7 and 13.2). Each door also has a Sliding Door weenie 0.025 m inside its sill (landblock_instance 0x7F682000 to 0x7F682005), which the door crossings already take. The offline runs have no doors, so the live rehearsal is their proof. Brighteyes's walks from the Refuge's arrival (44.8 m) and from the Burrow's drop (616.6 m) are pinned (`BrighteyesWalkDatTests`).
- **Clearance.** A two-pass chamfer with integer weights 5 (axis) and 7 (diagonal); the distance in nodes is the sum over 5,
  rounded, capped at 10, and 0 on blocked nodes. The tile border is open. It is within 1.5 nodes of the true distance (a
  5-7 chamfer overestimates knight moves by up to 8 percent). `ComputeClearance` can be re-run after a hand stamp.
- **Cost.** Holtburg 0xA9B4 builds in about 5 ms (median 5.3 ms; the first build with the JIT about 15 ms); a synthetic flat
  tile about 3 ms. The design had estimated 20 to 40 ms for a dense landblock; the cost is the 36,864 terrain probes and the
  stamps. The build's log line is `NavBuildStats.ToString()`: `navtile ms= statics= shadows= buildings=(by_bounds=) lanes=
  skipped(...) portals_skipped(...) no_terrain=`.

Every constant above is Lifestone's own, with the reason beside it; none is a retail value unless a retail function is named.

## The planner

**Addressing.** A `NavPoint` is a landblock (0xXXYY0000) plus landblock-local metres, as a retail position is. The map works
in global metres: `LandDefs.GetBlockOffset` from landblock 0x0000 plus the local x and y. The global node (gx, gy) is the
1 m node whose south-west corner is global metre (gx, gy): landblock x is gx / 192 and node x is gx % 192. The node east of
node 191 of one landblock is node 0 of the next; no carry between the id's bytes is ever formed. `NavMap.FromCellFrame` and
`ToCellFrame` convert retail positions; an indoor position maps to the land cell above it (the room graph owns indoor cells).
`FromCellFrame` normalises an outdoor origin past an edge into the neighbour, never an indoor one: an EnvCell's origin is in
its own landblock's frame whatever its value (the Black Spawn Den's rooms lie at y -139 and beyond), and the room graph and
the sight probe read the goal's local origin in the goal cell's frame (M4 4.2 F1: the normalised den corpse's goal sat 192 m
from the corpse and the trip planned 201 m into the rock).

**Steps.** A step goes to one of 8 neighbours. A diagonal needs both orthogonal nodes open (no corner cutting). A rise over
0.6 m (`NavMap.StepUpMetres`, the body's step-up, the one definition: the builder's `NavBuildOptions.StepUp` takes its default from it) or a drop over 2 m
(`NavMap.MaxDropMetres`, a conservatism) blocks the step. The exception is the land's walkable slope (`NavMap.StepRule`): with an end
flagged Slope and neither end SteepEdge, a rise passes up to `NavMap.WalkableSlopeRise` (1.126 m a metre, the gradient of a plane of
normal z `PhysicsGlobals.FloorZ`) times the step's length. A node's z is the land's plane at its centre, so the land between two open
nodes is continuous, and with no too-steep triangle under either square the body runs up it. Before this rule every slope over 31
degrees was one way, down: the 41-degree land up to the Aerlinthe Reservoir Portal's well in 0xB5EA (0.87 m a metre, which a bare
body runs up) left the portal's plateau with no way in.

**The coarse graph (level one).** Each tile's 64 land cells (24 m) are flood-filled into regions over the steps that pass
both ways, so a wall or a ledge splits a cell into several regions. Regions link where a step leads from one to the next
(a drop links one way only), inside the tile and across its edges. The graph is rebuilt per tile on `Attach`; `Detach`
drops the links into the tile. `NavMap.Version` counts attaches and detaches.

**The fine search (level two).** Coarse A* over the regions (cost and heuristic: the distance between region centroids)
gives a corridor of land cells. Fine 8-neighbour A* (octile heuristic) runs first bounded to the corridor plus one land
cell (`CorridorRing`), then once at plus three (`WidenedRing`), then unbounded over every attached tile. `NavPlanResult.Widened`
says which. A coarse graph with no corridor goes straight to unbounded.

**The cost.** A step costs its length (1, or the square root of 2) times (1 + 2 x SlopeCost/255 on a slope node (`SlopeWeight`
2), + 18 more at SlopeCost 255 (`SteepEdgeWeight`), + 40 on a SteepEdge node (`SteepTouchWeight`) + 0.3 per node of clearance under 5 (`ClearanceWeight`, `ClearanceSoftNodes`) + 3 on water (`WaterWeight`)), plus 1 per
metre that a drop exceeds the step-up (`DropWeight`). Every addend is non-negative, so the octile heuristic stays admissible
and open flat ground costs exactly the octile distance. `TieBreak` 1.001 weights the heuristic so that equal-f nodes go
deepest first; a plan may cost up to 0.1 percent over the optimum.

**Pooling.** The node states, the decrease-key open heap, the corridor stamps and the coarse arrays live between plans and
grow only with the map. A warm replan allocates only its result (352 B in Release for a three-vertex route).

**String pulling and the route.** The node path is pulled to vertices by lattice line of sight (0.5 m samples, clearance at
least 1, legal steps between samples), galloping and then binary-searching from each vertex. A pulled segment never crosses
water, a slope, a steep edge or a scar the node path kept off, nor more of the creature layer than the node path between it (below). Each
vertex carries its node's z. Then the route is **straightened** (nav-natural-steering): a vertex goes when the vertex kept
before it sees the one after it by the same rule at clearance 2 (`StraightenMinClearance`), up to four passes. The gallop
stops at the first point it cannot see, and the lattice's sight is not monotone along a winding node path, so the pull left
vertices a straight run does not need; the clearance is one more than the pull's because a small static's collision can
reach past its stamp (TODO(nav-static-footprint)). `NavRoute` exposes the vertices, the horizontal arc length, `PointAt(s)`,
`NearestArcLength(p)` and `DistanceFrom(p)`, which the runner and its 3 m off-route test (`PathPlanner.OffRouteMetres`) use.

**Goals.** A point goal on a blocked or scarred node is `GoalBlocked`; there is no silent snap. An object goal arrives at
any open node within its `Range` (at least 0.75 m, `MinObjectRange`); sight is left to the runner's sweep.

**Scars.** `NavScars` are discs with a life (30 s by default, on an injectable `TimeProvider`). They are the run's own
overlay and are never written into a tile. The planner refuses a step into a scar, except outward from inside the scar the
start stands in.

**The horizon contract.** A goal beyond the attached tiles plans to a horizon goal: the open node on the attached area's
outer edge that the start reaches on the coarse graph and that lies nearest the segment from the start to the goal
(`Status = Horizon`, `HorizonPoint`). The runner walks it and, once `NavMap.Version` has changed and the body is within
60 m of the route's end (`PathPlanner.HorizonReplanMetres`), plans again to the real goal. At a horizon with no new tiles the
body stands and the keys are released; no rung is taken. A room goal works the same way (M6 4 W1, `m6-walk-goal-tile`): when the goal room's landblock has no tile attached, `IndoorOutdoorRoute.Plan` plans the outdoor part toward the room's **land point** (`IndoorOutdoorRoute.LandPoint`: the outer end its door's lane will have, 2.5 m out from the sill along the outward direction, known from the room graph's `ExitsToOutside` alone) as a horizon, and the runner's horizon replan builds the lane and room route once the tile attaches. Of the room graph's exits whose rooms reach the goal, the shortest straight walk (start to land point, then the rooms) is planned toward; the result is always `Horizon` (never an arrival), with `Outdoor` and `Exit` set and no lane, no rooms and nothing inside.

**The land graph.** The attached tiles cannot know the way round a lake or a crater's rim, so a walk whose way leaves them
turned back between dead ends. With the world's land as a whole (`PathPlanner.WorldRoutes`: the world walk's `world-routes.bin`,
each landblock's ground gathered into the parts a body walks round both ways inside it, and the steps between them;
docs/world-walk.md), a far goal's horizon is the first step of the land's route that leaves the attached tiles
(`TryWorldHorizon`), and a goal in view that the fine search cannot reach is walked toward the furthest step of that route the
search did reach (`TryWorldRoundBy`); the route's next landblocks go to the streamer. Without it, the planner is as above.
- **Loading.** `--autopilot-land-graph=<file>` names it. The game's play host (`LandGraphHost`, first in `Main._Ready`) and the
  headless host read it once at the start and hand it to `LandGraph.Supply`. Every leg's planner then takes it
  (`JourneyLegPlanner.Land`, a search of its own per planner, since a search is not thread-safe). A missing file, another format
  or another tile version stops the start by name.
- **The tile version.** The file records `NavMap.TileVersion`, and `WorldRoutes.Load` refuses another ("stale world routes"),
  and a file from before versions were recorded. `NavTileVersionDatTests` fingerprints four real landblocks' tiles and regions
  at that version: a change to the tile builder or the regions fails it until the version is raised, and the graph is then
  built again (`graph`, docs/world-walk.md).
- **The proofs.** `tools/auto-ground.ps1 -LandGraph <file>` plans the walk proofs of a ground's way in or a quest place by the
  same file. The proof's cache key then records `land_graph` (its tile version), and a run without the land graph, or with
  one of another version, refuses that ground or place by name (`GeneratedGrounds.LandGraphRefusal`). The way in's search reads the same file: a chain's surface walk between two components the graph joins no way on foot for is taken out before any walk proof (docs/session.md section 217.1).

**The tiles still loading (M6 7 N).** A plan that fails `no-path` or `no-horizon` while a landblock on the straight line from the body to the goal has no tile waits: keys up and the route dropped, while the host's corridor feed goes on. Each map change plans again (`why=tiles`). Every tile there and still no way is a genuine no-path at once. The bound is `HorizonWaitSeconds` (30 s), and the failure then names the tiles. The cause seen live was `CollisionStreamer`'s kept corridor landblock (`KeepBehind` 1): it kept the last dropped landblock attached across teleports, so the goal's tile stood alone beside the ring round the Refuge and the planner could not reach it.

**Named failures** (`NavPlanResult.Reason`): start-not-attached, start-blocked, goal-blocked, goal-scarred,
no-open-node-in-range, no-horizon, no-path. The creature layer's costs never fail a plan; its walls (a creature she cannot beat, or
`--walk-losing-group=wall`; docs/session.md section 200.6) are scars, so a plan with no way out of them fails. A point goal with a stop tolerance
over the default (a thing not yet in view, walked to by its placed spot and its use range) whose own node is blocked is reached at the nearest
open node within that tolerance, as an object goal is: a villa guardian's spot lies on its villa's building stamp (F-1172). A point goal that is a place to be, not an exact spot (`NavGoal.OpenWithin`; `TravelRequest.OpenWithin`, the outdoor fight walk's cell visits at half a cell, 12 m), whose own node a static covers, moves to the nearest open node within that reach: the plan says so (`NavPlanResult.MovedGoal`, `NavPath.MovedGoal`), and the runner takes the moved point as its goal and arrives there (log `the goal's spot is under a static: it moves to the nearest open spot`). Live: Dora's hunt at Kryst, where two of the ground's cell spots stand on buildings (`PlaceGoalDatTests`).

**Measured** (warm medians of ten plans, 2026-10-23): a 1 km plan over six hand-built tiles through a
dense wood (120 boxes a tile, 4 percent blocked, about 40 percent of the ground under the clearance cost; 64k nodes expanded,
the whole 72 m corridor) takes 6.3 ms in Release (15.6 ms in Debug); open country (20 boxes a tile) takes 1.1 ms in Release
(3.0 ms Debug). String pulling is 0.1 ms of it. The test is `PathPlannerTests.A_one_kilometre_plan_takes_low_single_digit_milliseconds`
(Tier=Timing).

## The room graph and the doorway-lane join

Indoors the wayfinder is `RoomGraph`. Nodes are the landblock's EnvCells; the vertices are the doorway pairs of
`CellRoutePlanner` (a waypoint 0.7 m before a portal in the room being left, one 0.5 m past it in the room entered, both at
the portal's centre over the floor). `Plan(fromCell, from, toCell, to)` is a shortest-walk search: Dijkstra over the
crossings, where each crossing costs a further 0.5 m, so that of two equal walks the one through fewer doorways wins. It
returns the `CellRoute` that the Academy route uses. `FindPath` is the fewest-doorways search; `PlanScripted` is the den's
leg (goals at 0.5 m, a stop at the room's `RoomFrame`).

The Academy, shops and hunting grounds share one indoor planner. `RoomGraph` supplies
the same step check for a direct walk, a detour, and each shortcut through that detour.
The floor grid can go around a body, a kept portal, a pressure plate or an avoid box
even on level ground. A box still adds a cost when no way around it exists. A solid
obstacle blocks the step.

The two settings on `CellRoutePlanner(cells, maxLean, headSlack)` control doorway clearance.

- `maxLean` (default 0: the upright rule, normal z at most 0.1) is the largest vertical part of a doorway's normal that is
  accepted. The den uses 0.3, because its plazas' doorways lean about 11 degrees (normal z 0.196). The fit test is projected
  on the flat normal, so a leaning doorway is judged by the opening a human walks through, not the tilted polygon.
- `headSlack` (default 0 on `CellRoutePlanner`, 0.05 m on `RoomGraph`) is how far under 1.8 m the lintel probe lies. Renald's
  room 0xA9B40141 is reached through doors exactly 1.8 m tall (13F to 140 to 141), which the 1.8 m probe misses by no margin.
  Across the Academy (0x8602) and the den (0x0105) no portal changes with it; in Holtburg 17 of 319 do (the shops').
- `CrossingMetres`, `JoinToleranceMetres` and `DefaultHeadSlackMetres` are Lifestone's own constants.

**Floors at doorways (M6 4 W4).** A portal is walked as a doorway when a human fits through it and the floors either side meet its sill within the step-up, 0.6 m (`HasFloorsAtSill`); a portal no doorway by the fit test is walked when the two cells' walkable floors share an edge on it, opposite each other and within the step-up in height, at least 0.96 m long, with a standing human's column over it in one cell or the other (`FloorCrossingOf`): Tusker Cave's ramp rises through a hole in the floor above (0x5B460113 to 0x114), Tusker Burrow's corridors part along slanted planes over a level floor (0x5748020E to 0x20F, normal Z 0.857), and the den's plazas' leaning doorways are floor crossings too (the den reaches all 12 spawn cells at lean 0). A straight walk inside a room that leaves its floor or runs into a static object goes round through the floor polygons' centres and corners (`FloorDetour`). That holds for a walk that starts and ends in the same room too, in a room with a floor polygon of its own (m6-holding-walk, docs/session.md section 192): before, such a walk was planned straight whenever no portal, plate or body refused it, and it ran into the furniture (Dryreach's Creature Magic master behind his counter, the Facility Hub's Blackmire portal). A room with no floor polygon (a landing on a static, a slab) keeps the straight walk. The physics confirms every floor crossing of the island's dungeons, the den and the Academy's hive (IslandDungeonWalkDatTests).

**Floors below, stairs and pits (M6 4 W6b).** A cell with no floor polygon stands on the floor of the cell under a level portal in its floor when that floor lies within the step-up under it (Tusker Abode's corridor 0x5C4501AE to 0x1B2 over its bridge); a real cell with no physics polygons at all is no floor (the Abode's crossroads 0x1B7 over a 6 m pit). A level portal a stair or ramp climbs through is walked when the physics' ground (the fixed world's step down, which sees the stair's static object) runs from the cell below's floor through the hole to where a body stands in the cell above, each 0.25 m sample within the step-up of the last (`CellRoutePlanner.StairOf`): Holtburg's inner stair 0xA9B30103 to 0x10A (the static Setup 0x020001B4, a ramp of about 46 degrees) and Archmage Cindrue's 0xA9B40117 to 0x11B; the climb's points are walked between the approach and the push. A drop is never walked: a walking body stops at a pit's brink (retail's edge slide, `CTransition::edge_slide`, 11.6096 0x0050BEA0), and the client's port has no fall-damage rule (ACE's `HandleFallingDamage` is the server's), so the Abode's far half is reached by a jump (M6 14 pits: a profile's `jumps`, `CellRoutePlanner.JumpsFrom`, `NavRunner.Jumps.cs`) and its lower level only by a drop, one way (`TODO(m6-abode-lower-level)`).

**Floors the physics finds (the Lady Aerfalle quest's places).** Where neither cell's polygons hold a floor at a doorway's sill, the landblock's fixed world is asked (`CellRoutePlanner.GroundAtSill`): ground in the cell 0.75 m and 1 m past the sill, past the body's radius, within the step-up of the sill, from which the ground leads on down (each sample within the step-up of the last) to more than the step-up under the sill or onto a floor polygon. Zaikhal's stair 0x7F900104 has one floor polygon at 144.0 under a ramp rising to 147.18 at its doorway to 0x7F900105 (147.2), so Kuyiza bint Zayi's room 0x7F900112 was a pit edge away; it is now planned from the street door by the stair, and the body walks it (one rung). The top of a static in the hall 0x7F900119 under its balconies is no such floor: no ground leads down from it. A stair through a hole whose static runs over the lower cell's floor polygon and on into the next room (the Aerlinthe Reservoir Portal's well 0xB5EA0101, the static's walk 0.9 m over its ramp polygon) never rests on that polygon, so its foot is the first sample more than the step-up under the hole over a floor of the cell below (`ClimbHole`'s second descent); the portal cell 0xB5EA0102 is planned from the door 0xB5EA0104 by 0103, 0100 and 0101, and walked.

**A hole over a ramp floor (M6 5 W).** A level portal with no static object under it is probed as a stair when a cell under it has a sloping walkable floor polygon (normal Z from retail's FloorZ 0.664 to under 0.99, `CellRoutePlanner.RampMaxNormalZ`) reaching under the hole: the Cave of Alabree's mouth floor 0xA7B30103 (z 30.12) opens through a hole into the slab 0xA7B30102 (0.12 m), and a second hole onto the ramp floor of 0xA7B30101 (normal Z 0.79, z 30.12 down to 24.80 over 6.9 m), which ends at the portal room 0xA7B30100's doorway. The foot of such a stair is found on the ramp itself: a body standing on a slope rests 0.48 x (1/normal Z - 1) over the plane under its centre (0.13 m on the ramp), `CellRoutePlanner.FootRestOn`. Over a ramp the stair's tops, taken in 0.05 m bands of height (`StairTopBandMetres`), are tried nearest the ramp's centre line first, so the descent runs down the ramp's middle and not off the hole's lip; a static stair keeps the plane's order. The room graph now plans 0xA7B30104, 0103, 0102, 0101 and 0100, and a walking body goes down the ramp into the portal room and out by the mouth (`AlabreeEntryCaveDatTests`). Where the physics' ground probe misses the ramp, the confirmer steps the body there from where it last stood and takes the ground it lands on (`RouteConfirmer.TryBodyStep`), so the confirmer walks it (`TownNetworkWalkDatTests`, the Alabree entry case).

**The other entrance caves (way-in walks).** The same cave turned another way, and the caves of environment 0x0D0003DF, were no stair, so every walk to their portals failed `no-doorway-lane-reaches-the-goal` at its first plan, from however far (the generated ground a-cave-018b: from 0xAD9B003E, 1,470.6 m out; docs/session-log.md section 217 has the run). Two causes, both in the stair search (`CellRoutePlanner.StairOf`). A ground probe whose start sphere overlaps the hole's lip finds nothing, so the samples down the ramp depended on their phase: from 0xB59D0103's lip at (84.575, 131.885) a probe from z 55.05 to 55.70 found nothing and one from 55.75 to 56.05 the ramp at 55.479. Over a ramp floor the stair's probe now tries again from 0.3 m higher and from 0.6 m lower, counting only ground within the step-up (`GroundRetryLifts`); over a static stair it does not, since there the retries found climbs a body walks badly (Holtburg's cellar stair 0xA9B40147 to 0x0146, hugging its wall: the world walk's place walk from the cellar to Scribe Renald the Younger took 10 recovery moves where it had walked round by the street clean). In 0x0D0003DF the physics' ramp lies over the cell's floor polygon (0xC5800101: 0.80 m over it at (36.32, 107.98), 0.23 m by the doorway into the portal room), so no sample rested on it; over a ramp, when no sample does, the foot is the first sample in the cell below that lies the step-up under the hole's plane. A static stair keeps the first rule alone. Pinned by `EntranceCaveStairDatTests`: five caves in both environments and four facings plan mouth to portal room, a far walk to a cave's portal plans a horizon toward its mouth, and a body on the offline rig walks from the land into two portal rooms with no rung and no refusal.


**Stairs a probe misses (way-in walks).** The static ramp 0x020003C4 (5.2 m high, 0.2 m in every 0.25 m) joins the floors of a building layout used by the Defiled Temple's wings (0xA8E0) and the Lost Garden's ruins (0xB131), and the way-in walks to rooms down it failed `no-doorway-lane-reaches-the-goal`. Two causes. Over a static stair the search's ground probe ran without its retries (`GroundRetryLifts`), and under a slab between two holes (0xB131011C over 0xB131011D, and 0xB1310112 over 0xB1310108) a probe started from the sample before found nothing, so the descent stopped 0.5 m into it; the search is now made again with the retries when it finds no stair without them, so every stair found before is unchanged. And the door cells of the temple's wings (0xA8E00106, 010B, 0110, 0115) were ledges: their only floors are two strips 0.5 m wide either side of the stairwell, and the body stands on the ramp's top between them. A cell a stair through its floor lands in is no ledge (`CellRoutePlanner.IsLedge`). In the temple and by 0xB1310108 the ramp's foot runs past the lower cell's floor to the next room's doorway, so the stair is the search's second kind (the first sample more than the step-up under the hole), and the walk goes on down the ramp inside the cell. Pinned by `RoomFrontsDatTests`: the rooms plan from the door to the temple wing's entry room 0xA8E00103 and to the Tatters room 0xB131011D, and a body on the offline rig walks from the land to each with no rung and no refusal.

**Floors a static carries (M6 7 J).** A cell can have no floor polygon and still have a walkable floor, when a static object standing in the cell under its floor portal rises to that portal: the Facility Hub's two towers, static 0x02000623 (part 0x0100189E, the world's own rows: a block 3.9 m deep and 6 m high whose top is the landing, and a ramp running 11.9 m off it, solid to the floor, with raised kerbs), in 0x8A0201C9 under 0x8A020211 and in 0x8A02015F under 0x8A0201C1. Two rules read it, neither a list of cells. A doorway into such a cell has a floor at its sill when the physics finds one within the 1 m step-up past it (`CellRoutePlanner.StaticFloorPoint`; only a floorless cell with a static's origin inside its floor portal's hole is asked, so no other room builds the physics). A ramp that ends past its hole's own cells is a `StaticRun` (`CellRoutePlanner.RunsFrom`): the room graph's edge from the floorless cell to the cell at the ramp's foot and back, whatever cells it passes over, because the doorways of those cells lead under the ramp, not onto it. A run follows the ground in a straight line of probes every 0.25 m (`Follow`, with no stack: each step into the same cell or one its portals join) down to a cell's own floor more than the step-up below the doorway; a level walk across a floorless cell is its doorways' own. Named limits: a ramp that turns is no straight line, so it has no run; a static standing in the floorless cell itself is not read; a body high on a ramp starts in the cell it stands in, so the plan's next point is the doorway's approach under the ramp, and it takes a rung or two (pinned at two) to pass it. The hub's nine portals are walked from the drop (`FacilityHubWalkDatTests`: front walks of 100.8 m to 163.9 m, 19 s to 34 s, rung 0, no wall frame).

**The join with the tile.** `ExitsToOutside` lists the portals that lead outside (`PhysEnvCell.cs:24`,
`CellPortalData.LeadsOutside`) that a human fits through: the cell, the sill point (the polygon's centre at its lowest z) and
the outward direction. `TryJoin(tile, entryCellId, out lane)` finds the tile's `NavDoorwayLane` for the same door: the same
entry cell, its sill within 0.75 m of the exit's sill, the same way out. Holtburg has 24 exits, and all 18 of the tile's
lanes join (the five doors above the ground have no lane). The doorway test of `CellRoutePlanner.Fits` (normal within the limit, then four probes: 0.2 m and 1.8 m above the
sill, and 0.48 m either side at 1 m) is the same test the tile's lane cutter uses outdoors, so a lane exists exactly where
the room graph has an exit a human fits. The lintel probe is the same too: the cutter probes 5 cm under 1.8 m, as the room graph does (`NavBuildOptions.HeadSlack`,
the world walk's W8): it probed at the full 1.8 m, so a door 2.5 m wide and 1.79 m tall, a design found across the dats (0xE74E01A7), was an exit with no lane,
and every walk through it ended no-path though the body walks it both ways. Holtburg 0xA9B4 gains the lane of 0xA9B40177 (20 lanes).

**Holes in the land.** A level portal that leads outside is no doorway, but its cell's floors may run down from its rim: the Olthoi tunnels' building 0x01004031 (0x18B4, 0x7F8F and others) opens through one level polygon 13 by 12 m, 2.2 m over the cell's origin, onto a bowl of 14 floors down to a hole onto the ramp 0x18B40100. `LevelExits.Rims` gives eight ways over the rim, each 0.5 m inside the edge; the room graph makes each an exit where the cell's floor lies within the step-up under it, and the tile builder cuts a lane for each that `LaneStairs` walks down the shell to the ground (its points are the lane's climb). Both cut the same points, so they join as a door's lane and exit do. From outside the mound, Garaena's tunnel 0x18B40102 is planned over the rim and walked (24.5 m, rung 0).

**A start on a deck.** A start more than the step-up over a blocked node, on no lane's climb, walks down the shell it stands on when its floors lead to the ground (`NavTile.DescentFrom`, the builder's `LaneStairs.FindFrom` from the body itself, kept per quarter metre; the tile holds its landblock's collision for it). 7413's drop at the Aerlinthe landing, (84, 105, 26) in 0xBAE8001D on building 0x01000F67's deck 2 m over the land, was `start-blocked`; the deck's north side ramps down, and the walk off it arrives.

**Doors that open into each other.** Where buildings stand wall to wall (Viamont 0x31D6 and 101 other landblocks over the dats), a door of one opens straight
into a door of the next, with no ground between; each door's lane runs into the other building, so no plan joined the two rooms. Two exits of different cells
whose sills lie within 0.75 m, face opposite ways and stand within the 0.6 m step-up are a pair (`RoomGraph.PairedDoors`), and the room graph walks a pair as a
doorway, from 0.7 m inside the first sill to 0.5 m inside the second. Viamont's largest group of rooms joined on foot grew from 8 to 40
(`RoomGraphDatTests.Two_buildings_doors_that_open_into_each_other_are_walked_as_a_doorway`). Lifestone's own; the physics passes the outdoor cell between the
two portals.

`IndoorOutdoorRoute.Plan(planner, rooms, from, toCell, to)` composes the two graphs. Of the tile's lanes whose door the room
graph has and whose rooms reach the goal, the outdoor `PathPlanner` plans to the lane's outer end (2.5 m out), the lane's
centre line leads in to the sill, and `RoomGraph` plans from the entry cell to the goal; the cheapest whole walk wins. The
result carries `Outdoor`, `Lane`, `Exit`, `LanePoints`, `Rooms`, `Inside` (everything after the outdoor route, as retail
positions) and a status (`Found`, `Horizon`, `NoDoorway`, `OutdoorFailed`) with a constant reason. `NoTile` is gone (M6 4 W1): a missing tile of the rooms' landblock plans a horizon toward the rooms' land point (see the horizon contract); with no tile at all the start is not attached either and the plan fails `start-not-attached` (`OutdoorFailed`). From the
Holtburg lifestone, Renald's shop 0xA9B40141 is reached by the lane into 0x150 (51 m outdoors, cells 150, 13F, 140, 141)
and Thelnoth's cellar 0xA9B40111 by the lane into 0x115 (155 m, cells 115, 111). A start outdoors more than the step-up over the node below it, and within 2.5 m of a climb's point (across and in height), is on the stairs or the deck (`IndoorOutdoorRoute.DownTheStairs`, M6 7 A): the tile is the ground, so the walk goes down that climb to the lane's outer end first and plans from there, for an outdoor goal and a room goal alike. Only a replan or a resume up there meets it.

**The room graph's lean (M6 5 W).** `IndoorOutdoorPathSource` builds its graphs at `RoomGraph.BuildingDoorwayLean` by default (both constructors), so the town walks and the lanes agree; `RoomGraphDatTests` joins Holtburg's 19 lanes at that lean.

**Two landblocks' rooms** (M6 4 W1, closes `cross-landblock-rooms`). `IndoorOutdoorPathSource(planner, goalCells, startCells)` holds the goal's landblock's rooms and the start's of another landblock. A start in the start's rooms walks out as `PlanOut` does (the rooms to a door the tile has a lane for, the sill, the lane out to its outer end), then `IndoorOutdoorRoute.Plan` in to the goal's room over the goal's rooms (a horizon toward their land point while their tile is missing); an outdoor start plans as before over the goal's rooms. `Rooms` is the graph of the rooms the last plan started in (the start's until a plan starts outside them); each plan gives both graphs the creature layer the runner set on `Rooms`; `Avoid` leaves a cell out of its own landblock's graph. Measured on the dats (`GoalTileDatTests`): Holtburg's healer room 0xA9B40111 to the Life apprentice's catalog stop 0xA9B30100 plans as one walk, cells A9B40111 A9B40115 A9B30104 A9B30100, and the physics confirms it; on into his room 0xA9B30102 it plans too and the physics refuses the push onto his counter (`HoltburgScrivenerWalkDatTests`, the reason the catalog has the stop).

**Renald's back room is not walkable.** Renald's back room 0xA9B40141 lies behind the counter. The room graph plans 13F to
140 to 141, but the floor of 140 and its doorways sit one metre above 13F's: the ground probe finds no walkable ground there,
and the placement in 140 is refused as NoValidPosition. With 140 left out the graph plans 145, 143, 142, 141, and the ground
probe refuses the crossing at 142 (139.40, 13.35). Unconfirmed, the walker climbs onto the step at (135.82, 13.93, 94.97) in
13F and is Blocked after 12 rungs. So 0x141 is not walkable on foot. **The shop goal is the front room 0xA9B4013F**, 57 m
from the lifestone, reached in 0 rungs. Since M6 4 W4 the plan refuses it: the thresholds 0x140 and 0x142 sit 1 m over the floors either side, so their doorways fail the sill rule and 0x141 is NoDoorway. A step inside a room stays the runner's to judge (TODO(room-steps)). Since M6 4 W6b a stair or ramp through a level portal is walked too (Cindrue's own cell routes).

**Creatures.** `RoomGraph.Creatures` (a run's `NavCreatures`, set by the runner at each plan; null for a run without a feed) raises the cost of every straight walk of the search (start to approach, approach to push, push to the goal) by its exposure to the discs, with the outdoor weights. `Plan(fromCell, from, toCell, to, ignoreCreature)` leaves the goal's own creature out (`RoomPathSource` passes the goal's guid). Without a layer, or with an empty one, every plan is today's (`IndoorCreatureLayerTests`). A source with a room graph (`RoomPathSource`, `IndoorOutdoorPathSource`) is an `INavRoomSource`: the runner gives its graph the creature layer and runs straight through its rooms.

**Statics by their shape (M6 7 Q).** `CellRoutePlanner.InStatic` and the crossing's `StaticNear` read a static as a `StaticBody`: its origin's disc as before (the origin no more than 0.5 m under the floor nor above a standing human), and one more disc per collision cylinder and sphere of its Setup, by the shape's real height (its top more than a step over the floor, its bottom under a standing human) and its real centre, radius and a body's width (`FloorCornerClearanceMetres`). An origin need not be a foot: the Cave of Alabree's pillars 0x02000205, 0x02000208 and 0x02000209 have a cylinder from 1.87 m under the origin, 3.75 m tall, so the old rule left them out. The discs only add. A crossing's approach stands too (`CrossingStands` samples the walk's first point): the rock 0x020000A5 in 0x016201CF sits on the centre crossing's approach. `RoomGraph.RoomFrame` takes, of floors equal within 1%, the first whose centre no static stands on (`InStatic`, no physics, so the frame builds no world). A larger floor is never passed over: a walk stops short of a centre it cannot stand on.

**Objects of shapes only (the world walk's rooms, W8).** Retail tests an object's physics BSP parts when it has any, else its cylinders, else its spheres (`PhysStaticObject.FindObjCollisions`). So an object with no physics part and a shape taller than the step-up is read by those shapes alone (cylinders if it has any, else spheres), and its Setup radius round the origin is not added: the pillar 0x02000248, a cylinder 3 m in radius and 10 m tall, has a Setup radius of over 5 m, which closed whole 10 m rooms round it, so the detour found no way and the walk was left straight through the pillar. An object with a physics part keeps the rough discs, and low clutter (every shape under the step-up) keeps its radius, because the foot cannot cross it either (0x02000175, a ball 0.15 m across). An end of a detour inside an exact disc (a body beside the pillar, a doorway's point by a ball) first steps straight out of it, at most `StaticEscapeMetres` (1 m), and the steps from that point are probed for ground every 0.25 m (`GroundAlong`), since the floor test sees no wall. Pinned by `RoomStaticShapesDatTests` (0x00AF017A to 0179, 0x00020198 to 019C).

**Objects with physics parts (the world walk's rooms, W8).** For an object with physics BSP parts the planner's disc (its Setup radius or the GfxObj's physics sphere) only bounds the solid, so inside the disc and out to a body's half-width past it (`ProbedReachMetres`) the body itself judges (`StaticBody.Probed`, `FootStands`): the foot finds ground within the step-up and the human Setup 0x02000001 is placed there, as the pre-check's placement probe, moving no more than 0.1 m. A staircase 0x010000D6 rising across a 10 m corridor (env 0x0D0000D8, repeated over 120 landblocks) had a disc covering the whole room, so no detour stood clear of it and the walk ran into the stairs past a lane 1.5 m wide beside them; the body test finds the lane. The whole body matters under a bunk's top board 1.49 m up (0x01060182: the foot fits, the body does not), and the reach past the disc on Holtburg's upper landing (0xA9B3010A), where a 2 m table's edge lay past its disc. A walk's end inside such a disc has no centre to step out from, so the nearest point within 1 m where the body stands is searched ring by ring (`NearestStanding`). The answers are cached per 5 cm. Dryreach's Master Scrivener of Creature Magic is now walked to at his own point, round his counter (`TownNetworkTripDatTests`). A lone GfxObj with physics parts stands in the way by its solid's real height, the vertex bounds placed as it stands, not its origin's (the world walk's building exits): 0x01004DAE in 0x59660204 has its origin 2.3 m over the floor and its solid reaching under it, so the origin rule called it overhead and walks across the room ran into it; 20 room walks are clean for it. A Setup with no radius of its own (`CSetup::radius` 0) is solid only by its parts' physics BSP, and had no disc at all: it is read by the box of its physics parts' vertex bounds in its rest pose, seen from above, as a probed disc (`PartsReach`), when its box reaches no more than 4 m from its centre to a corner (`PartsReachMostMetres`), since a ramp is such a Setup too and the body walks on it (the Facility Hub's 0x02000623, 9.3 m). A staircase in a room is read too: 0x02000396, 5.7 m long and 4.8 m tall, runs along a room's side in a house layout repeated over a hundred landblocks. Inside its disc the foot's probe judges, so walks go round its side. A first rule, at most 3 m and no taller than a standing human, left the stairs out. A bed 3 m long across 0x0043010C's doorway (0x02001051, repeated over many dungeons) had walks run straight across it; with the deeper corners below, 1,715 room walks are clean and 93 worse. Pinned by `RoomStaticShapesDatTests` (0x000C011F to 0120, 0x01060182 to 0184, 0x59660204 to 0205, 0x01EB032E to 032F, the bed in 0x0043010C).

**Ledges (the world walk's rooms, W8).** A cell can have a floor and doorways and hold no body: a plinth 0.5 m wide and 0.5 m high along a room's walls (0x62440115 and 0118, in a layout repeated over hundreds of landblocks). The room graph walked legs onto it, which no body stands on. `CellRoutePlanner.IsLedge`: every walkable floor of the cell is narrower than a body (0.96 m, its smallest extent across any edge), and the foot finds ground within the step-up at none of the points every 0.25 m over them (`LedgeSampleMetres`, the pre-check's probe); a doorway into or out of a ledge is closed. A doorframe cell is as narrow, but its floor holds the foot: probing only each floor's centre called 0x01680137 a ledge, because the mesh 0x01000A69 stands in its mouth with a lane open beside it, and so split rooms a body walks between in three landblocks; the grid keeps it open. The samples keep 0.05 m in from every edge of the floor (`LedgeRimMetres`): at the outer corner of an L-shaped edging round a room's corner (0x00110107 and 0102, env 0x0D000599, repeated over dozens of dungeons) the body balanced with its centre on the floor's diagonal edge, mostly off it, and the edging counted as a room. False without the dats. Pinned by `RoomStaticShapesDatTests`.

**Wide openings (M6 7 G).** A doorway is walked through its polygon's centre unless a static object stands there. `CellRoutePlanner.CrossingOffsets` asks the physics (the same ground samples as the pre-check, gated by a static object of either cell near the centre) and gives the nearest clear crossing either side; `DoorwayPairs` hands both to the room graph's search. The pillar 0x0200020E stands on the portal's centre in the scrivener halls: Holtburg 0xA9B30100 and 0103, Ecutha's lobby 0xA9B40127 and 012A, Stonehold 0x64D50133 and 0136, Fort Tethana 0x2581016D and 0170. `FloorDetour`'s vias must stand (the foot's ground probe), and each floor corner has a second candidate on its bisector, 0.58 m from both edges, and where that one does not stand a third twice as far in, at most halfway to the floor's centre (`FloorCornerDeepMetres`; the world walk's W8: walls thicker than the floor's edge held the foot off every corner of 0x0043010C). A sample refused on a walk inside one room the path entered leaves out that room, not the door after it (`NavRunner.AvoidCellOf`); the Town Network's 0x00070144 is the case, where a crossing beside its stone ring stands and the walk across its central dais does not. Where no chain over the centres and corners walks, points 1 m and 1.5 m round each end of the walk are tried too (`EndRingMetres`), each step to or from one sampled for ground (the world walk's W8: a place in a pocket beside a dais, 0x720201F7); only as a fallback, since taken first they replaced detours that walked. A doorway's push, 0.5 m into the room entered, must find ground every 0.1 m from the doorway, or it is taken at half the distance (`PushStands`; an arch through a thick wall, 0x0287010E). The planner's probe world is one per landblock per structure library (a `ConditionalWeakTable`), because a graph is rebuilt for each cell a run leaves out.

**Furniture across a wide opening.** The ground probe starts a step up (0.6 m) with a foot 0.48 m in radius, so it also takes for ground a surface up to 1.08 m up. The table 0x020002FB, its top at 0.93 m, stands across the middle of the doorway from 0x01E8016E to 0x01E8016F, and the crossing through the middle passed the probe over its top; the body stopped at its side. A walk of a role that crosses beside furniture (`CharacterRole.CrossesBesideFurniture`: the swordsman's do, the mage's do not) also asks that the middle be climbed by the step, sampled every 0.1 m (`CellRoutePlanner.ClimbsByTheStep`), and takes the nearest clear crossing beside it. `JourneyLegPlanner.CrossBesideFurniture` tells the leg's own room graph, and the memo keeps both answers. A hunting ground's graph, which all its walks share, never asks it. Of the world's 1,114,039 doorway crossings 1,312 differ, in 397 landblocks. Pinned by `HubFirstPlanDatTests` and `LostLightWalkDatTests`.
## The runner

`NavRunner` (`Movement/Wayfinding/NavRunner.cs`) acts only through `IActionApi.Move` (Command forward, back and turn;
sidestep; ChargeJump and Jump; `SetRun(run, Automation)`) and reads only `INavBody`, the body as the controller reports it
(`ControllerNavBody` in both hosts). It is stepped: `Start(goal, now)`, then `Step(now)` once a frame after the physics step,
with `Pause()`, `Resume(now)` and `Dispose()` (which unsubscribes the human key). It never blocks.

Paths come from an `INavPathSource`: `OutdoorPathSource(PathPlanner)`, `IndoorOutdoorPathSource(planner, RoomGraph or
LandblockCellSet, lean)`, or `RoomPathSource`. A `NavPath` is waypoints (cell frame and a doorway flag), with status Found,
Horizon or Failed, and the cells it enters. Sources made from a cell set are `INavCellAvoider`s: a cell the physics refuses is
left out and the room graph is rebuilt without it.

With a two-landblock source the runner gives its creature layer to `Rooms` before each plan and reads `Rooms` again after it (M6 4 W2): a plan made from outdoors runs straight in the goal's rooms. Over a composed path planned from inside the start's rooms, `Rooms` is still the start's graph, so in the goal's rooms the indoor straight run aims at the next vertex only (never through a wall, only slower) until a plan starts outside the start's rooms.

**The straight run** (nav-natural-steering; the owner's ruling, 2026-10-24: the characters were always turning, where players ran in straight lines and
turned rarely). Outdoors over the lattice, towards a vertex that is not a doorway or indoors, the body aims at a route
**vertex**, not a point a few metres ahead: the farthest one, from the next up to the first past max(10 m, 3 times the speed)
of arc length, that it may run straight to. Every skipped vertex lies within 2 m of the line, the lattice sees the line at
clearance 2 off water, slope, steep edges and the run's scars, and the line crosses no more of the creature layer than the route does.
Within max(3 m, 0.4 s of running) of its aimed vertex it aims at the next one when it sees it, so the turn is taken at the
corner. No turn key is pressed within 6 degrees of the aim's bearing (`HeadingDeadBandDegrees`), so the body runs straight and
turns at the corners.

**Indoors** (nav-indoor-steering, M5 item 2), over a room path with the body in a room: the same straight run. The body aims at the farthest room vertex, up to the first past the look-ahead, that it may run straight to. Every skipped doorway vertex lies within 0.5 m of the line (`DoorwayPassMetres`, the room graph's push tolerance), so the body still goes through each doorway. The line, at the body's radius (0.48 m: the centre and both sides every 0.5 m, 1 m above the floor), stays inside the body's cell and the cells the route enters between (retail's `CEnvCell::point_in_cell`, as `LandblockCellSet.Contains` tests it). With a `RouteConfirmer`, it runs no further than the physics' sweep reached at plan time (a 0.48 m sphere, 1 m up, from each room vertex to each later one until one is stopped: `PhysicsWorld.SweepViewer`, the confirmer's wall-check transition), and it takes no more of the creature layer than the route does. The turn rules are the outdoor run's (the 6 degree dead-band, the release rule, tracking past 1 m off), and a press also waits while the heading's line passes the aimed vertex within its tolerance (0.5 m; 0.25 m for the goal), since near a vertex a few centimetres off are many degrees. Outdoors towards a doorway it is P5a's pursuit, as before. **Through a doorway at a run** (M5 item 2 fix F6, D47): on a room graph every cell-to-cell portal is a doorway vertex, and the thin-doorway walk within 3 m of each (`WalkNearDoorwayMetres`) made the live round-2 mage walk 52 m of a den leg with no creature near. Indoors the body now runs through a doorway between two rooms (`NavRunner.RunsThroughDoorway`) and walks near it only where the route turns more than 60 degrees there (`WalkSharpTurnDegrees`, the turn-in-place angle) or the physics' sweep from the vertex before it does not reach the vertex after it; the building's door (a neighbour vertex outdoors) keeps the thin-doorway walk. Measured on the dats, 12 legs from the arrival: the den 94 % of the metres walked at 2.56 m/s before, 4 % at 6.03 m/s after; Tusker Temple 97 % at 2.42 m/s before, 10 % at 5.18 m/s after, with no frame of wall contact and no rung (`IndoorRunThroughDatTests`; `IndoorSteeringTests.Doorways_between_rooms_are_run_through_not_walked_near`, `A_sharp_turn_at_a_doorway_is_walked_and_the_doorway_after_it_is_run`). The track passes a doorway vertex up to 1.4 m off at a run (0.5 m walking): the live watch looks for a jamb clipped at a corner.

**Shop doors and stairs.** On the same building route, a waypoint just passed gets 20 cm of extra tolerance so small corrections at a landing do not reverse the turn. A larger retreat or a new route can still bring the waypoint back. Overlapping doorway offsets can add two half turns to a nearly straight passage. The corner check ignores that extra revolution in buildings. Routes crossing the exterior use ordinary steering on stairs. These routes count the height still to climb in the approach distance and keep the landing on a sharp descent. Fully indoor routes already handle the turn with `StepCorner`. The seven walks in `HoltburgShopWalkDatTests` exercise both modes on the retail collision geometry at six Run skills.

**In a dungeon the walk near a doorway is half a metre (M6 7 F).** In rooms with no way outside (`RoomGraph.ExitsToOutside` empty, `NavRunner.DungeonRooms`), a doorway the body does not run through cost up to 6 m of walk, 3 m each side. Three things changed there. (1) The body walks only within 0.5 m of such a doorway (`WalkNearDungeonDoorwayMetres`), only before it, and not at all where its straight run aims past the vertex (the line passes it within 0.5 m and the cells and the sweep hold it; a corner in progress does not count as aiming past). (2) That walk lasts through the turn in place (`_doorwayWalk`). A measured fact of the physics: forward let go from a walk stops the body in about 0.3 m, forward let go from a run coasts it about 2 m over the turn, and the run key pressed while forward is up glides it on at run speed with no forward key (the Lodge's leg 0x0283 left its route that way, a replan, before this rule). (3) Within 3 m of such a doorway forward waits for 30 degrees of heading error, not 60 (`TurnInPlaceNearDoorwayDegrees`): with no walk there, a run begun 50 degrees off the aim swung metres wide. A building's door and rooms and the land keep the full 3 m and the 60 degrees, since those passed live. The 2 m walk before a stop is unchanged. A body standing in a dungeon that would run off a turn in place still 60 degrees off its aim first predicts the curve the run sweeps, from its top run speed (`INavBody.RunSpeed`, retail's `get_max_speed`) and the measured turn rate (`NavRunner.CurveClear`): at 7 m/s and 127 degrees a second the curve bulges 1.6 m off the straight line the plan confirmed. While a point of the curve leaves the rooms or meets a static where the straight run the same distance out does not, it turns on in place (`CurveTurns`, logged). The cave of Alabree's tour leg to 0x0162015C, begun facing away beside the pillar 0x02000209, ran into the gap between the pillar and a pot (two rungs) and now arrives clean (`AlabreeCaveWalkDatTests.A_leg_begun_facing_away_beside_the_pillar_turns_before_it_runs`). Buildings are left out: a building's doorway leads off its rooms onto the land, which the rooms do not hold. Measured on the dats (`IndoorRunThroughDatTests`, 144 legs of twelve dungeon profiles at run skill 230), the walked share of all legs falls from 0.189 to 0.039 in the Burrow, 0.030 to 0.016 in the Lodge, 0.220 to 0.066 in the Quarters, 0.171 to 0.076 in the Abode and 0.175 to 0.067 in the Holding. The 127 legs that arrive keep 0 rungs and 0 wall frames; the 17 legs the physics refuses replan as before.

**A body standing still turns before it runs (the world walk's rooms, W8).** On the way to an indoor corner (D134) the runner lets a heading error of up to 15 degrees ride and presses no new turn key in the last 2.5 m, since the body turns in place at the corner. Both rules are for a body already running along the leg. A body that starts a leg standing still, beside a static and facing up to 60 degrees off the leg, ran forward on its old heading and hit the static before it turned. For example, a staircase 0x02000396 runs along a room's side in a house layout repeated over a hundred landblocks; a body 0.33 m from its side, facing 12 or 25 degrees off its first leg, ran into the stairs and needed a recovery move. So the two rules apply only while forward is held, and a standing body takes the ordinary 6 degree dead-band. The stuck-pocket legs of M5 7 P7i, which began inside a corner's approach, now turn by the ordinary press, not by P7i's fallback. Pinned by `RoomStaticShapesDatTests` (0x42AE0109 and 0x46A50109) and `StuckPocketDatTests`.

**Tracking.** A heading is good only to half a physics step (below), about 3.4 degrees, which drifts about 6 m in 100 m, and
the physics confirmed the route's line, not the drift: the confirmer's placements allow only 0.5 m sideways. So while it aims at
the next vertex the body tracks back onto the route: past 1 m off (`CrossTrackMetres`) it aims at the route's point 2.5 s ahead
(never past the vertex) with a 4 degree dead-band, until it is within 0.3 m again. Near a static, where the lattice's clearance at
the body or 6 m ahead on the route is 3 nodes or less (`TightClearanceNodes`), it tracks always, with the pursuit's short lead,
so it keeps within about half a metre of the line. Without it, the belt walk through the streamer drifted 1.2 m off its route
and stuck against static 0x02000258 in 0xA8B3, whose collision reaches past its stamp (TODO(nav-static-footprint)), in about
one run in four. (The item first let a straight run drift to 6 m while it saw its aim; that made the stuck worse and is gone.)

**The turn key.** The body turns only when the physics steps (`PhysicsGlobals.MinQuantum`, 1/30 s; retail's), so a running turn
of about 150 to 230 degrees a second (the runner measures it) moves the heading 5 to 8 degrees a step, and a heading is good to
half a step. A held key is let go when the error is within half a step (`TurnReleaseQuanta`), or once the error has changed
side, and **a release is never held back**. The dead-band is never under three quarters of a step (`DeadBandMinQuanta`), and a
press waits 0.2 s after the last change unless the error is past 60 degrees. P5a held releases back for 0.2 s too: a 0.2 s
press overshot the 5 degree tolerance into the other side's key, 9 to 11 key changes a second round a corner. Forward is held
within 60 degrees of error, otherwise the body turns in place.

**The pursuit** (outdoors towards a doorway vertex: P5a's). Pure pursuit with a lead of max(2 m, 0.6 times the speed) in arc
length, never past the next doorway vertex; outdoors the lead is clamped to the farthest route vertex the lattice can see. A
press needs 5 degrees of error. The body walks within 2 m of a stop and within 3 m of a doorway vertex, half a metre in a dungeon (M6 7 F). Keys are sent only on
change: `KeyChanges`, `MaxKeysPerSecond`, `Turns` (turn keys pressed) and `KeyChangesPerMinute` report the rate.

**Plans.** The runner replans when it is 3 m off the route, when a creature
walks onto the route ahead (below), and follows the horizon contract above; each plan's log line names why (`start`,
`off-route`, `horizon`, `creature`, `refused`, `stuck`). Every path is confirmed (`RouteConfirmer`) before a key is pressed. A
refusal outdoors scars the sample (1.5 m); a refusal indoors leaves out the cell the segment was entering. When the refused sample's way on is the goal's own room, the room it stands in is left out instead (M6 4 w6a: Fort Tethana's Grand Master's east door room 0x2581016D, a step; the plan then takes the west door). Three refusals **in a
row** (no path confirmed between them) end the run Blocked. P5a counted them over the whole run, and the 2 km forest run meets
two at its start (small statics the tile under-stamps, TODO(nav-static-footprint)), so one more anywhere ended it.

**The same plan refused (M6 7 Q).** A replan that reproduces the refused path ends the run at once: Blocked, "the physics refused the path and the replan reproduced it" (`NavRunner.SameWaypoints`, to the centimetre, in `StepConfirm`). The world has not changed, so the same samples would be refused; the live log had the same 35.702 m twice. A doorway's other crossings are already candidates of the search (`DoorwayPairs`), so a plan that stays the same has none left. The cap of three refusals in a row stays for plans that differ.

**The ladder.** Progress is arc length (in the last 2 m: the arc minus the distance to the end). A `Blocked` run is one leg's failure: the fight's and the journeys' den walks recover it (`LegRecovery`; three in a row end the walk; section 52). If progress stays under
0.25 m for 1.5 s with forward held and the body on the ground (or 6 s whatever the keys), that is a rung:

1. back 1 m;
2. sidestep left 1 m, then right 2 m;
3. a charged jump forward (`JumpCharge.FillSeconds`, 1 s);
4. scar the node a metre past the furthest progress (radius 1.5 m) and replan.

Each move gives up after 3 s. Two metres of progress past the point where the ladder began end it. The fourth rung of the
third plan is Blocked, with the message "stuck after 3 plans and 12 rungs; nearest static 0x... in cell ... at (...), d m
away" (`RouteConfirmer.NearestStatic` over the 3 x 3 attached landblocks). The failure reason has the shape of `RouteDriver`'s:
`run '<name>' to <goal> plan <n> rung <n>: <why>; player in cell 0x... at (x, y, z)`.

**The gain bound.** Every replan, and every wait for the pilot's plan, restarts the stuck clock, so a body that walks, is turned back,
and replans never climbs the ladder. The run therefore also keeps its nearest straight-line approach to its goal. After
`NoGainSeconds` (180 s) of running without coming `GainMetres` (2 m) nearer, it ends Blocked with the reason `no-gain: ...`.
Pauses and the server's MoveTo do not count toward the bound, and a new goal starts it again. The case behind it: Kryst's shore,
cell 0xE5240008. That is shallow water in 0xE524 and 0xE424, south of the fully flooded 0xE425, a sea landblock that blocks
every body. A walk west from the island to Holtburg looped there for 35 minutes (F-1191).

**States.** Idle; Running; Waiting (`Pause`: keys released, route kept; `Resume` replans if 3 m off); Yielding (the body is
`ServerDriving`: keys released, nothing pressed until it ends); Arrived; ArrivedWithoutSight; Blocked; Interrupted
(`MoveIntents.HumanKey`: every runner key except the one the person pressed is released, because the bindings apply the
person's key before they report it); Failed (over 10 m in one step). An intent that ends DryRun, Refused, Cancelled or
NotImplemented is Blocked, with its summary and kind.

**Arrival.** A point goal arrives within `StopTolerance` (0.5 m; the keys are released) or `PassTolerance` (1 m; the keys are
kept when `Stop` is false), and an indoor goal also within 1.5 m of height. An object goal arrives within its `Range` of the
object's live place (the body feed's `TryPlace`, else the planned point; the planned point also counts), measured on the drawn
body every step before any stuck rung; when the goal names a room, the body is in it or nothing walls it off (`WallBetween`,
which passes creatures), and a contact with the goal object under the run's keys is an arrival whatever the range (M6 sprint,
`m6-vendor-reach`); the reason is logged (`arrived: the object is in reach reason=`). Then,
when it needs sight, `SweepViewer` (radius 0.3 m) runs from the eye (1.5 m) to the chest (1.0 m above the target point), then
the two tangents (0.5 m either side). That is Arrived, else ArrivedWithoutSight. No physics confirms the sight yet
(TODO(nav-sight-no-physics)).

**Verdict fields** (report-only in their first gate): `route_m= run_s= speed_mps= plans= replans= rungs= blocked=
corrections= where_max_m= turns= key_changes_per_min= creatures_max= creature_replans= creature_min_m=`. `corrections` and
`where_max_m` come from the `MovementAudit`, and read `none` without one; `creature_min_m` (the nearest a hostile creature's centre
came at a refresh, the goal's own left out) reads `none` before one was seen.

**Measured** (offline walker, explore mode, 2026-10-23): Holtburg lifestone to Thelnoth's cellar 0xA9B40111, 166 m in
23.8 s, 0 rungs; to Renald's front room 0xA9B4013F, 57 m in 9.6 s, 0 rungs; to the belt 0xA5B00032, 1,028.5 m in 136.3 s
(7.55 m/s), one plan, 0 rungs, 950 MoveToStates (7 a second, at most 10), 0 corrections; the den's 12 legs, 4 to 55 m each,
0 rungs.

**The straight run, measured** (the same walker through the streamer, 7.5 m/s, 2026-10-24; `HeadlessStreamerDatTests`):

| Walk | P5a's pursuit | The straight run |
|---|---|---|
| Holtburg to the belt 0xA5B00032 | 1,029.5 m, 3 plans, **468 turns**, 415 key changes a minute | 1,018.5 m, 3 plans, **53 turns**, 52 a minute |
| Holtburg to the forest 0x9FB50039 | 1,864.0 m, 6 plans, **806 turns**, 394 a minute | 1,844.5 m, 6 plans, **76 turns**, 42 a minute |

Both arrive with 0 rungs, the same in twenty runs of the class (the straight run before its tracking near statics turned 24 and
39 times, and stuck in about one belt run in four). Live: see m4-plan.md section 8, "the wayfinder's feel".

**A route of one waypoint.** The start and the goal snapped to one lattice point: `Steer` takes the next vertex as `min(1, count - 1)`,
so it never indexes past the list, and the arrival rule ends the run as for any route. A horizon route's one waypoint is its edge, so
that one is steered to. This closes `TODO(m5-nav-one-waypoint)`: before it, the straight-run clause indexed waypoint 1 of a list of one
and threw every frame (the last gate's melee journey wrote 8,642 traces).

**An empty path.** A path with no waypoints is never stored: the plan ends the run Blocked with `no path: empty-path (the path source
returned no waypoints)`, a named failure, not an exception. `Steer` repeats the check and ends Blocked with `empty-path (Steer was given
no waypoints)`; that is unreachable today.

**Keys let go behind the runner.** The runner remembers the keys it pressed and sends only changes, but a lost window focus lets
every held key and the run key go (`CommandInterpreter::LoseKeyboardFocus`, 11.6096 0x006B4130) without the runner knowing. The
controller counts those losses (`KeyboardFocusLosses`, read through `INavBody`); each running step the runner reads the count, and when
it has moved, every key it holds is pressed again, logged `the keyboard focus was lost and every key let go: the held ones pressed
again` and counted (`KeysPressedAgain`). The ghost pilot then finds the body one step off its plan and plans once more from there.
Before it, a body stood with forward believed held: the pilot planned four times, gave the route up, and the stuck ladder's first
rung was what moved her (`HoltburgFrontWalkDatTests`). Only the loss itself is answered: a key the controller lets go for its own
reasons is left alone, so the runner never fights the controller.

**Indoors, measured.** The den's 12 tour legs (the explore-mode walker at the fighter's run rate, physics confirming; `IndoorSteeringDatTests`): P5a's pursuit makes 205 turns over 305.8 m (0.670 a metre, one every 1.5 m); the straight run makes 40 turns over 294.6 m (0.136 a metre, one every 7.4 m), every leg at most 0.25 a metre, with 0 rungs. A den leg on the runner over the dats (`GroundWalkRecoverTests.A_den_leg_of_the_walk_arrives_on_the_runner_with_its_turns_a_metre_logged`: the first six legs of the den's tour from the arrival, fighter run skill 230) arrives on every leg, with 0 rungs, 82 turns over 647.7 m (0.127 a metre; legs 0.100 to 0.140).

### Predictive steering

The owner, 2026-11-15: walking that looks flawless, indoors and out, with legal physics, "because it's JUST MATH". Legal means the player's own keys only (forward, turn left, turn right, run), through the client's own movement and collision code, with no position ever written to the server; the key timings are computed, not guessed and corrected. `NavRunnerOptions.PredictiveSteering` (`Movement/Wayfinding/NavRunnerPredictive.cs`) is that controller for a dungeon's indoor route. It is on for the fight walks, the headless fight walks and the journeys; the world walk keeps the ordinary steering unless given `--predictive=on` (docs/world-walk.md), since its rooms run is the measure the ordinary steering's fixes are judged by.

**What it knows.** The body's motion, measured from its own moves (`NotePredictMotion`): the physics moves the body once an update (when 1/30 s or more of the host's clock has passed, so an offline walk at 30 steps a second updates every other step, at 60 every second or third); a key pressed between two updates acts for the whole of the next; a held turn key turns at a fixed rate (the walker's run measured at about 134 degrees a second, 9 degrees an update at 1/15 s; standing about 129); forward ramps the speed with a time constant of about 0.1 s, and a run let go coasts about 0.8 m.

**What it does.** After each update it plays the body's motion forward update by update over 1.5 s for each plan of keys it could hold: a turn now for so many updates with forward held or let go; none; a second turn that lines the heading up with the route's leg there or the next; near a stopping goal, forward let go now and the coast. Each plan's cost: distance off the route's line past a 0.4 m band (0.15 m in a stop's last 4 m), the heading off the route ahead at the end, the ground gained, a stop's miss of the goal, and each key change on the way (a reversal, a flip and a stutter cost more). The cheapest plans' tracks are swept at the body's radius (0.48 m) through the route's cells, the statics the room plans go round, and the physics (`PhysicsWorld.SweepViewer`): a block within max(2.5 m, 0.6 s of running) refuses the plan, one beyond costs. A turn now must beat holding on by a margin (no taps); a turn is held to the heading it was planned to; while the body is where the plan put it (0.15 m, a degree), the plan is followed for up to three updates without planning again. The route's line is simplified first (doorway pairs, a staircase's samples, a doorway's jog where the straight line keeps to the cells). Running turns onto the next leg are counted apart (`PredictCornerTurns`), so the D134 counters keep measuring the ordinary steering's turns in place.

**The fallback.** The ordinary steering takes the step, unchanged and every update, when no plan is clear after holding on 0.2 s (`PredictFallbacks`), on a route shorter than 3 m, on a dungeon's route with a leg within 1.2 m of a static the room plans go round (a pot, a pillar, a dais: the plans' discs are not the physics' shapes), outdoors within 8 m of a building's door ahead (`PredictDoorHandOverMetres`: its doorway rules line the body up and walk it through), where the route ahead passes over or under itself or doubles back in a hairpin or a U, while the body is in the air, after a second of no ground gained with forward held (`PredictGaveUp`), and on a runner with no `RouteConfirmer` to sweep with (`PredictHandedSteps`).

**Measured** (2026-11-16, the explore-mode walker at 30 steps a second, physics confirming):

| Bench | Ordinary steering | Predictive steering |
|---|---|---|
| Hubs, 40 legs (`HubWalkDatTests`) | 0 rungs; 1,718 key changes, 245 turn reversals, 208 presses with forward up, 78 forward re-presses, 176 corner turns in place, 697.8 s | 0 rungs; 1,602, 211, 184, 57, 154, 686.7 s |
| The den, 35 legs at run skill 273 (`IndoorSteeringTests`) | 0 rungs; 696 key changes, 125 presses with forward up, 0.0024 flips a metre, 273 s | 0 rungs; 624, 39, 0, 181 s |
| The eleven hunting grounds' every tour leg, 625 legs and 25 km (`IndoorRunThroughDatTests`' legs) | 0 rungs, 0 replans; 12,906 key changes, 1,373 turn reversals, 2,197 presses with forward up, 629 forward re-presses, 202 flips, 4,146 s | 0 rungs, 1 replan; 11,236, 1,002, 1,292, 325, 73, 3,411 s |
| The Cave of Alabree's tour, 16 legs (`AlabreeCaveWalkDatTests`) | 0 rungs; 734 key changes, 124 presses with forward up, 187.7 s | 0 rungs; 748, 127, 187.6 s (its routes run by statics: nearly every step handed over) |

Nine of the eleven grounds beat the ordinary steering on every count. The two caves whose routes mostly run by statics, and so are mostly handed over, are mixed: the Tusker Cavern 1,438 key changes to 1,400, 80 forward re-presses to 60 and 27 flips to 25, but fewer reversals and turns in place and 11 s faster; the Tusker Cave 1,694 key changes to 1,634, 87 forward re-presses to 85 and one replan (leg 0x0108), but 43 fewer reversals, 34 fewer turns in place and 13 s faster. The den's non-corner reversals rise from 0.019 to 0.029 a metre (the gate is 0.039): the controller's small trims onto a leg count there. The world walk's rooms run (`--predictive=on`, 60 landblocks, 24,608 legs): 3 more clean legs, 14 fixed and 11 made worse (rung arrivals in hubs' corridors), so the world walk keeps the ordinary steering. Not retail: Lifestone's own. 

**Outdoors** (2026-11-16, the owner's go-ahead for the land; `NavRunnerOptions.PredictiveOutdoors`, off by default, on for the fight walks and journeys by the owner's call the same day: fewer keys and longer straight runs are what looks human, and a slightly longer open-country run is fine). The same plans over the land's routes, with the land in place of the rooms: off the route's line by more than 0.4 m a track must stand on the land map at the straight run's clearance (2 nodes), off water, slopes and steep edges where the route itself does not cross them, and off the run's scars; within 0.4 m the route's own plan and confirmation stand. There is no physics sweep outdoors: at chest height over rising ground it meets the ground, and the land map stamps the statics by their physics. The free band is the straight run's own drift before it tracks back (1 m), and the window reaches the horizon past the next vertex, since a land leg may be 50 m long. The ordinary steering keeps a start from a standstill (its turn in place to within 60 degrees, then a run that turns the rest), the last 8 m to a building's door (its doorway rules), and a body standing short of its stop; an object goal's coast (a portal's 4 m) aims inside its range so the body is still running when it enters it.

| Outdoor bench (2026-11-16, 60 frames a second, the streamer and the physics confirming) | Ordinary steering | Predictive steering |
|---|---|---|
| Open country: the island's 17 drop-to-portal runs (`IslandRunDatTests`' cases) and the Barracks drop to Tusker Armory (`OutdoorPredictiveDatTests`), 18 legs, 11 km | 0 rungs, 19 replans; 1,552 key changes, 291 reversals, 32 turns in place, 21 forward re-presses, 1 flip, 3 swings, 1,427 s | 0 rungs, 19 replans; 1,168, 94, 22, 17, 1, 0, 1,429 s |
| The outdoor hunting grounds' hunts (the outskirts, the Low B belt, the north forest), 53 legs from Holtburg's lifestone, cell to cell | 0 rungs, 14 replans; 1,650, 254, 73, 26, 4 flips, 11 swings, 1,488 s | 0 rungs, 14 replans; 1,290, 71, 58, 7, 1, 3, 1,468 s |
| Holtburg's streets: every station's walk in and out and the walk-out rings (`HoltburgWalkOutDatTests`), 92 walks | 0 rungs, 20 replans; 4,190, 665, 279, 133, 50, 73 swings, 2,349 s | 0 rungs, 20 replans; 4,094, 624, 281, 133, 50, 74, 2,348 s |

The hunting grounds win on every count. Open country wins on every count but time, 2 s slower in 1,427 s (the horizon replans fall at other places, and the routes come out 4 m longer). The streets are even: most of their walks pass a building's door and stay the ordinary steering's. The owner switched it on for the fight walks and journeys the same day (fewer keys and longer straight runs look human; a slightly longer open-country run is fine). The world walk's outdoor walks are not yet measured with it.

**The polish** (2026-11-16, the owner: walking like a human is critical, and fewer key presses and longer straight runs are the way there). The runner now counts the keys the predictive steering pressed itself (`PredictKeyChanges`), the ground covered (`MovedMetres`) and the ground covered in straight runs of 10 m or more with no turn key (`LongStraightMetres`), all in `SteeringFields`. Counting which hand-over rule pressed the ordinary steering's keys showed where they were: the whole-route rules. A route with one leg within 1.2 m of a static was the ordinary steering's from end to end (7,100 of the benches' 19,800 keys: Holtburg's walks out of its halls, whose indoor pillars made their street runs the ordinary steering's too, the Facility Hub, the Tusker Cave, Cavern and Habitat), and outdoors a route that passed a building's door was too. Four changes:

- **Outdoors no route is handed over for its statics.** The rule now holds in dungeons only; outdoors the land map stamps the statics by their physics.
- **Doors by distance.** Outdoors the ordinary steering takes over 8 m before a building's door, not for the whole route (6 m: a recovery move at Dryreach; the whole window ahead: 1,251 of Holtburg's keys still the ordinary steering's).
- **Top speed through a doorway.** The run's top speed measured indoors (a hall's doorway walk, 5.6 to 5.9 m/s) was carried onto the land, where the body ran 9 to 10 m/s off the porch: a turn planned at the slower speed swung 3 m wide and the runner replanned off-route (Holtburg's Journeyman and Scrivener of Creature Magic, Archmage Cindrue). A cell change between indoors and outdoors now starts the measure again from the body's own run speed.
- **The curve check in buildings** (the ordinary steering's). The walk in now ends at another spot, and the ordinary steering's start from a standstill inside Dryreach's Master Scrivener of Creature Magic's hall ran its turning curve into the counter (two rungs). `CurveClear`, the dungeons' turn in place while a run's curve would meet a static, now runs in buildings too on a runner with `PredictiveOutdoors`.

| All benches, 2026-11-16 (Holtburg's walks, the hubs, the island and the Armory run, the outdoor hunts, the eleven grounds; predictive steering on, as the journeys and fight walks run) | Before the polish | After |
|---|---|---|
| Recovery moves (rungs), replans | 0, 54 | 0, 54 |
| Key changes (a 100 m) | 19,824 (28.5) | 19,160 (27.6) |
| Turn reversals, flips, swings | 2,100, 132, 206 | 1,792, 127, 156 |
| Turns in place, forward re-presses | 1,862, 553 | 1,867, 493 |
| Ground in straight runs of 10 m or more | 61 % | 64 % |

Holtburg's walks carry it: 4,556 keys to 3,832, reversals 721 to 408, swings 88 to 40, forward re-presses 147 to 85, straight runs 71 to 80 % of the ground; 6 more turns in place and 3 s slower in 2,518. The dungeons are unchanged; the island's runs vary by some 40 keys from run to run (the confirmer's time budget), and the outdoor hunts are even.

**Tried and set aside** (the numbers for the next step):

- **Driving the dungeons' routes by statics.** With the rule gone in dungeons too, the Hub went 1,602 keys to 1,324, the Tusker Cave 1,694 to 1,472, the Cavern 1,438 to 1,248, the Habitat 1,098 to 914, with fewer reversals and turns in place (all benches: 18,178 keys, 1,649 reversals, 135 swings). Handing over only the stretch near a static was worse than either steering alone, as the rule's note said. But driving them is fragile: the Cavern's leg 0x0221 gained a replan, and once the turn bug below was fixed, a corner cut 1.5 m past the confirmed line ran into a static the sweeps did not see (Tusker Cave 0x011F, a rung). Next: a static test by the physics' shapes, the band held to the confirmed line on a leg by statics, and a stop with forward held handed over at once.
- **A turn past 180 degrees.** The plans' longest turn is half a circle at the slower rate, so at the faster rate it reaches 184 to 200 degrees; the held turn's end is measured the short way round, so such a turn is let go after one update. Counting the turn down by the heading's steps and capping it at 180 degrees fixed the Cavern's U (0x0221: 94 keys to 68, no replan) but, with the static rule gone, let the body spin round in the Cavern's pots and later cut the Tusker Cave corner above. With the rule kept, the cap moved the dungeons both ways; it waits for the static work.
- **Dearer keys.** Doubling the key weight (with reversals, flips and stutters) cut another 5 to 8 % of the keys, but a 7 % nudge of the off-line weight then gave one to three recovery moves where the weights here give none.

**Shopping walks and the Town Network** (2026-11-16, the owner watching Qwinnie live: spinning while shopping, running into walls in the hub). A bench replays the live run's legs as she walks them, chained: the buff bot to Shopkeeper Renald the Elder, on to Archmage Cindrue, Monyra the Jeweler and back, out to the Network portal; the Network's arrival to the Facility Hub, Uziz and Refuge fronts and back; the Facility Hub's arrival to the Quarters front and back. Its keys, turns and swings match the live log's (the hub leg 24 keys to the live 22).

- **Wall touches are logged.** The physics' own step now records what stopped it, with the normal (`PhysicsObj.LastTransitionObstacle`, as `TryTransitionTo` did); the body reads it (`INavBody.Contact`, `ContactNormal`), and the runner counts and logs each touch of a wall or an object while it moves the body (`the body touched a wall`, with the place, heading, keys and which steering held them), with `short_taps=` (turn presses under 0.1 s), `wall_touches=`, `object_touches=` and `contact_s=` in `SteeringFields`, now printed on every `run ended` line. Report-only.
- **A run starts only where its turn reaches the way ahead** (`RunStartReaches`, indoors). A body that runs and turns follows a circle of radius speed over turn rate (some 4 m), and a point inside it is never reached: from the Network's arrival facing away, the start at 60 degrees off ran round the doorway 4.3 m ahead, turned 240 degrees, stopped and turned back. The run now waits, turning in place, until the next vertex at 2.5 m or more lies outside that circle with half a metre to spare. Nearer than 2.5 m the old start stands: in a cramped shop the rule asked for a heading within a few degrees and the body shuffled to a recovery move (Ecutha the Tailor's corner).

| Bench, 2026-11-16 | Before | After |
|---|---|---|
| The live legs (16): keys, wall touches, swings, seconds | 422, 17, 5, 198 | 398, 13, 4, 192 |
| All benches (15 sets): rungs, replans, keys | 0, 54, 19,160 | 0, 53, 18,944 |
| All benches: reversals, forward re-presses, swings, seconds | 1,792, 493, 156, 9,467 | 1,733, 416, 153, 9,464 |

The Holtburg walks swing 25 times where they swung 40; the Cavern and the Habitat swing more (24 and 9, from 13 and 7).

**Found and left for the next step** (the bench's numbers):

- **The pedestal in the Network's corridor** (0x00070144): a round room with a dais and a pedestal 3.5 m across between two doorways split by a post, each lane a body's width. The room plan's vertex beside the pedestal stands at the body's contact distance (a probed static: the foot stands there), so a run on the line grazes it; most of the hub's touches are there and at the doorways' posts. A margin from statics where the room allows is the planner's (the world walk's) to weigh.
- **The run key changed as forward goes up glides the body on.** Approaching Renald's door from the street, forward went up 1 m short of the corner as the doorway's walk began, and the body glided 2.5 m on at a walk with no forward key (into the door's frame on the way back); with the run key left as it was, the coast was 0.8 m and no touch. Holding the run key while forward is up fixed that door but moved two fragile Holtburg starts to recovery moves (the Journeyman Scrivener of Creature Magic's stair head, the tailor's corner), and in the dungeons it undid the Lodge's doorway walk (the Facility Hub's ramp top, two rungs). Letting forward go a coast short of a sharp corner, with no turn key held while coasting (a turn held through the coast carries the body 2.3 m from 9 m/s), cleaned the door but took the tailor's start to a recovery move.
- **One-update taps.** At 60 updates a second a third of the predictive steering's turn presses last one update (17 ms, about 2 degrees). A shortest press of 0.07 to 0.15 s in the plans raised the keys 7 to 16 % and the reversals with them; the plans steer by those taps.

### Turning on the run (sessions 128 and 193)

The sprint's runs 6, 9, 10 and 11 let forward go mid-walk to turn in place 1,162, 267, 114 and 55 times (the study of their `MoveIntent` lines). The ordinary steering does it at every turn past 60 degrees (30 by a dungeon's doorway, `NavRunner.Steer`), and D134 at every indoor corner (`StepCorner`). Session 128 built the alternative, behind four `NavRunnerOptions`; section 193 benched and walk-tested each alone, fixed what it found, and turned two on:

- **`TurnOnTheRun`** (on): a running body past the stand limit keeps forward held where the turn's arc is clear (`NavRunner.RunArcClear`, `NavRunner.Arcs.cs`). The arc is the body's own: its speed between its physics moves (`ArcSpeed`) and its top run speed (`INavBody.RunSpeed`), the run turn rate measured from its own turns (`_pRunRate`; retail turns 1.5 times faster at a run, `MotionInterpreter.RunTurnFactor`), and one physics update straight first. It is swept at the body's radius through the route's cells, out of the statics the room plans go round, through the physics (`PhysicsWorld.SweepViewer`), within 2 m of the route (`PredictOffRouteMetres`), and clear of the kept portals and the pressure plates. An aim inside the turning circle is not clear. It applies only in a dungeon's rooms, with a `RouteConfirmer`, not by a doorway and not in the stop's walk zone (walked, she turns at two thirds of the run's rate: an arc held there circled the goal in the world walk's 0x002A). It clears rarely: by the time the aim is 60 degrees off, the body is at the bend. The bench's 3 turns on the run were all in stop zones, so it now takes none on the bench or in the world walk's rooms.
- **`CornerArcs`** (off, `TODO(m6-arc-walk-tests)`): a D134 corner is run round on its arc. It begins where a turn begun then lands on the next leg's line (`ArcLanding`, from her place, heading and speed after the key's update), not r tan(θ/2) before the snapped corner point; a landing already 0.3 m past the line (`TrackReleaseMetres`) is late and stood and turned. It begins only once the other side's key has been up `TurnKeyMinSeconds` (no flip), ends once the heading reaches or passes the next leg's, and the vertices behind its landing on that line count as passed. On the bench it cuts the hubs' stops from 196 to 125 and the dungeons' from 2,645 to 1,847; the rungs over three frame rates are the off steering's (17 off, 18 on, at the same fragile places). Off because six walking tests still fail with it (section 193).
- **`HoldRunKey`** (off, `TODO(m6-run-key-settle)`): a dungeon doorway's walk is held for `RunKeyHoldSeconds` (three ramp constants, 0.3 s) and while forward is up. The run key's change reaches the body's pace only once the motion's queued links have played (0.65 to 0.75 s after a held walk in 0x7202), so the hold made the next change late, and it walks more and stops more on the bench.
- **`RunThroughDoors`** (on): a building's door is run through where the line from the waypoint before it to the waypoint after it passes the doorway within 0.5 m and the physics sweeps it clear (`DoorLineStraight`), the body's heading lines it up (`RunsThroughBuildingDoor`), and the next place it walks again lies at least `DoorRunSettleMetres` beyond (both walk zones and the run-up to top speed over the key's settling time), so it is no faster there than after a walk through the door. Holtburg's shop doors are walked as before: each is followed too closely by the next door.

Section 193's tables, per option alone, with the arcs' faults and the multi-frame-rate bench, are in docs/session.md.

**On by default** (session 128): every count is the run's own. `Start` resets them (`ResetRunCounters`), so a `run ended` line is the leg's. A run its caller drops before it ends writes the line too, as `run ended Cancelled` with the reason (`NavRunner.Cancel`, and `Dispose` of a run not ended): the fight's cancelled legs and a journey leg that ends by its own measure are on record. The fight's leg line reads them directly; `creatures_max_walk` and `creature_min_m_walk` read the runner's life (`LifeCreaturesMax`, `LifeCreatureMinMetres`). New report-only counters are in `SteeringFields` and the bench's columns:

- `stops=` and `stop_s=`: forward let go mid-walk and pressed again, each stop logged with the steering that let go;
- `run_flips=`: the run key changed back within 0.3 s;
- `door_walk_s=`;
- `arc_turns=` and `arc_corners=`.

### The ghost pilot

The one-collision goal (docs/retail-oracle.md, "The goal"): the pathfinder decides with the client's own collision and motion, and she is
piloted straight to the spot with no corrections. `NavRunnerOptions.Pilot` (`GhostPilotHost`; `Movement/Wayfinding/GhostPilot.cs`,
`NavRunner.Pilot.cs`) is that pilot. It plans a walk's keys by running them on the ghost of her body (docs/physics.md section 17), so every
candidate is her real body's own motion through the real collision, and then plays the plan back. It holds no model of her motion: no
turn rate, no ramp, no coast length. It takes a dungeon's indoor routes and the land's, where the predictive steering ran; that steering
and the ordinary one take what it leaves. Not retail: Lifestone's own. `--pilot[=on|off]`, on by default.

**A route counts only once the ghost has walked it.** Before the first key, the route's whole plan is made on the ghost. The route is
piloted only when the ghost reached the goal, no physics step of the plan met a wall, an object or an edge
(`PhysicsObj.LastTransitionObstacle`), and letting the last keys go at its end met nothing either. Otherwise the route is the other
steerings' from its start, as it was before there was a pilot, and the log says why (`the pilot leaves the route to the other steerings`). The route confirmer still samples each route first;
the ghost's walk is the stricter test, of her body and not of probes.

**The plan.** The steering line is the predictive steering's (the route simplified, `SimplifyRoute`) with each ramp's ends kept, since the
pilot measures heights along it: a ramp that turns back under itself has two legs at one place seen from above. A straight run is good
while it meets nothing and keeps within 0.4 m of the line (1 m on the land, 1.5 m near a bend of 15 degrees or more: a turn on the run
cuts the corner), or is coming back to the line. At each decision the pilot runs the straight run ahead on the ghost for 3 s, then forks
a ghost for every turn that may begin in the next 1.2 s: the key pressed after physics step k, held n steps. It keeps the turn whose run
gets furthest along the line while good, if that is at least 1 m further than running on, and only if a stop from the turn's end, run on
the ghost, meets nothing. The straight line from a turn's end ranks the candidates and the ghost's run judges them, furthest line first,
so few are run. Where something stands in the way within the 1.2 s and no turn on the run gets past it, she stops where the coast, run
on the ghost, comes to rest a metre short of it, turns in place to the heading whose run gets furthest (each heading within 40 degrees of
the line ahead is tried), and runs on. The run key goes down with the first key and is part of the plan.

**The land carries no height** (`PilotRequest.Line`, `NavRunner.PilotLineHeight`). The pilot measures how far she is from her line with the
line's height too, since a dungeon's ramp may turn back under itself. The height between two vertices is the straight slope between them,
which is right on a floor and wrong on the land: on the hill between Renald's shop and the Archmage's hall, 28 m down in 110 m, the
ground lies more than 1.5 m off that slope, and a body on its line read as metres from it. The plan then offered no turn on the run
(`candidates=0` with her exactly on her heading), ran on, and stopped to turn in place, or found no heading at all and left the route. A
vertex on the land now carries no height, and a leg with such an end is measured seen from above only. With that the shop walks' bench
has no route left to the other steerings and at most three stops mid-walk on a trip.

A floor over the land is not the land (`NavRunner.PilotOverTheLand`). An outdoor vertex more than `ArrivalHeightMetres` (1.5 m) over the
tile's ground under it stands on a raised door's stairs or its deck (`LaneStairs`), and keeps its height: seen from above, the ground
beside the flight and under the deck is the same place. Without the height a plan to Brighteyes' door in the Refuge ran along the ground
and came to rest under the covered walk, 5.6 m below the door. A line that ends before the goal also asks its end's height of the
arrival (`PilotRequest.ArriveHeight`).

Three strict rules keep a turn in place from ending the plan (the hub legs at Run 15 and 100 lost three and four legs of 40 without
them). They are a whole plan's (`PilotRequest.Strict`): one that does not end clean under them is made again without them before any
step of it is played (`GhostPilot.BeginAgainLoose`), so a walk the plainer rules pilot is never lost to the stricter ones. A plan played
while it is still being made (a body knocked off its plan, with no thinking thread) keeps the plainer rules.

- **The stop with the most room.** Where no clean stop rests a metre short of what stands in the way, she takes the clean stop that rests
  furthest from it, not a coast into it.
- **A run she can stop.** A heading whose run from rest meets something inside the 1.2 s is kept only if a stop after the run's first
  step, run on the ghost, meets nothing. Without this she was started towards a wall she could no longer stop short of.
- **The wide search** (`WideTurnSearchDegrees`, `GhostPilot.WideTurns`). When no heading within 40 degrees has a clean run that gains
  ground (she stands against a wall across her line, facing it), every heading within 100 degrees of the line, to either side, is tried:
  the run along the wall takes her clear, and the turns on the run bring her back to the line.

**The opening coast is hers.** A plan asked for while she still moves begins with her coast to rest, no key pressed. What that coast
meets (the last walk ended with her sliding along a wall) is not counted against the plan (`GhostPilot.OpeningCoastMet`): before, a walk
that began where the last one ended against a wall was never piloted.

A plan that still finds no heading says what the headings met: how many were tried, how many met something at their first step and what
(the object's id, or the wall's cell and normal), how many left the ground, left the line, or could not be stopped.

**The arrival.** A stopping run ends with her standing on the spot. The other steerings end the run as she enters the arrival radius and
let every key go there, the run key too, and a run key that changes as forward goes up glides her on (2.5 m against a coast of 0.8 m:
"Found and left for the next step" above). The pilot's plan lets forward go on the step whose coast, run on the ghost with the run key
still held, meets nothing and rests inside the radius nearest the spot; the runner plays the coast and ends the run after the plan's last
step, when she stands (`NavRunner.PilotRests`, `CheckArrival`). Three rules keep her from stepping round the spot:

- **A run that reaches the line's end without arriving is worth less than one that stops short** (`MissReach`), and an arriving run is
  worth more the nearer it passes the spot, so the last turn is chosen to point at it.
- **She never runs past the spot.** Where the straight run passes it without arriving and no turn arrives, forward goes up on the step
  whose coast rests nearest it, and she turns to it from rest.
- **The walk in** (`WalkIn`). A run from rest, however short, carries her 1.3 m, further than the radius is wide. Where no coast from the
  run rests inside the radius, the run key goes up as she nears and she walks the last steps; standing within 1.5 m of the spot (3 m after
  a stop short of it) she turns to face it and walks in. Forward goes up on the step whose coast rests nearest the spot.

**The playback.** A plan is a list of physics steps: the keys held for each, and her place after it. After each step the body takes
(`PlayerMovementController.PhysicsSteps`) the runner compares her place with the plan's, within 1 mm and 0.05 degrees, and sets the next
step's keys. A body where the plan put it needs no decision. A body that is not (a server correction, something that moved, a frame so
long that two steps ran) is planned again from where it is; more than three times on one route and the route goes to the other steerings.
The frames of a plan are exempt from the runner's replan at 3 m off the route: the ghost ran them through the collision. Counters:
`PilotConfirmed`, `PilotPlans`, `PilotDifferences`, `PilotHandOvers`, `PilotFrames`, `PilotGhostSteps`, `PilotPlanMilliseconds`.

**Stopped short.** A spot that stands against a wall may leave no step that reaches it without touching (the Town Network's room of the
Facility Hub portal: the spot is 0.47 m from the wall, the radius 0.5 m). A plan that cannot go on clean with her at rest within 1.5 m of
the spot ends `StoppedShort`: it is piloted to there, and the other steerings take the last step.

**The steady step.** A planned step must be the step she takes. At 60 frames a second two frames are 1/30 s to the last bit, and retail's
30 Hz gate lets physics run after two frames or three as their sum falls; on a real clock the steps are 33 or 50 ms by chance. So a piloted
player steps physics on a steady step of 0.034 s (`MovementOptions.SteadyStepSeconds`, docs/physics.md section 12), and the ghost ticks by
the same step. A rig with a fixed frame gives the runner its frame instead (`NavRunnerOptions.FrameSeconds`), and the ghost ticks frame for
frame as the rig does. With neither there is no pilot. A long frame is caught up one steady step at a time, and the server's echo of each
position she reports constrains her on a known step, which the ghost takes it to as well (docs/physics.md sections 12 and 17): the leash
to the server's last echo scales her steps down, so a ghost that is not leashed as she is does not walk as she does.

**Threads.** `GhostPilotHost.TakeLive` syncs the mirror world, reads her weenie into `PilotWeenie` and copies the body, on the game thread.
With a thinking thread (`NavRunnerOptions.Thinking`, docs/thinking-thread.md) the route's whole plan is then a holding job there. Without
one the plan is made in the runner's step (the rigs, the headless host).

**Live movement.** Game and headless journeys, wayfinding and combat create their runner through
`WalkRunnerOptions.Create`. It binds the current character's keys, movement controller, collision checks,
hostile creatures, NPC bodies and doors. Hosts provide the world, timing, audit and planning services.
The simulator reads the current run rate on each plan. Predictive steering discards its measured top speed
when the character's run rate changes, including after buffs, skill changes and encumbrance changes.

**Confined turns.** Keep a clean running plan. If both normal running simulations fail at an indoor bend
of at least 45 degrees with a short approach or exit, try running closer to the line. Only if that also
fails, try walking through that bend. Brake one physics update plus the coast before the turn, bounded
between half a metre and two metres. Run again half a metre beyond that radius to avoid toggling the key.
All attempts share one deadline and step budget. The same physics and collision checks apply. If the trial
fails, use the usual fallback. An indoor heading that meets a wall head-on can no longer qualify as passing
a doorway merely because its straight projection comes within half a metre.

**The lead.** A plan made on the thinking thread takes physics steps to make, and she is not frozen meanwhile. So such a plan begins with
a lead (`PilotRequest.LeadSteps`, `GhostPilot.LeadFrames`): the keys she holds at the snapshot, held for that many steps, which the ghost
runs first, in the runner's step. Her keys are not touched while the plan is made. When it is back the runner joins it at the step she
has reached (`Live.PhysicsSteps` since the snapshot), after checking that her body is where the plan's frame for that step put it.

- **Standing** (no forward key; a turn in place lets its turn key go first): the lead is 4 steps, 0.14 s (`PilotStandLeadSteps`). A plan
  back after its lead is made again with a longer one, doubling to 96 (`PilotLeadMost`), and the runner keeps the longer lead for the rest
  of its run. A delay beyond 96 steps sends the route to the existing fallback steering immediately. A standing
  plan also has a wall-clock deadline of 96 physics steps in the game. The wait with keys up does not count
  towards the stuck timer. Otherwise planning alone could cause a backstep, sidestep or jump.
  In the fresh character's run of 2026-11-24 a plan took 36 ms at the median, 77 ms at the third quartile and 220 ms at the
  95th percentile (pilot_ms over pilot_plans of its 378 piloted `run ended` lines), so four steps cover three plans in four. The lead was
  12 steps before: 0.27 s more standing at each plan's start.
- **On the run** (a route first met with forward held, or a plan made again in mid-run), in a dungeon's rooms: the lead is
  `NavRunnerOptions.PilotRunLeadSteps` (12), and it must be clean. A lead that meets anything leaves the route to the other steerings at
  once, with her keys as they are. The plan has a deadline two steps short of the lead (`GhostPilot.Deadline`,
  `NavRunnerOptions.PilotLeadDeadline`): one not made by then is declined, and one back after its lead leaves the route, since she has
  run past what the ghost checked.
- **On the run on the land** the route is planned with the pilot at doors (below), the same way. Without it the route stays the other
  steerings'.

**The pilot at doors** (`NavRunnerOptions.PilotDoors`; `--pilot-doors`, on by default). A building's rooms and its doorways are the
pilot's too, and a shut door is a planned stop:

- **To the door.** The line ends at the first point of the route from which the door is in the server's reach (`PilotCut`), however the
  route bends between there and the doorway: she must stop for the door once, and a stop there saves the turn in place that a bend before
  the doorway would cost. The plan brings her to rest there (`PilotDoorStopMetres`, 0.3 m), and its line ends at that point to the
  decimetre. The reach is the door's own use radius, as its CreateObject sent it (`NavDoor.UseRadius`, else `DoorUseReachMetres`), and
  her body's radius, measured from her centre to the door's place. ACE measures between the two bodies' cylinders (`WorldObject_Use.cs`
  IsWithinUseRadiusOf), so this is inside its rule by the door's radius. Of the world's placed doors 23,318 have a use radius of 2 m and
  the 3,030 apartment doors 0.5 m (weenie type 19, `weenie_properties_float` key 54). For a door with the short reach the plan's stop is
  nearer than the doorway rules' stand-off, and the door step waits for it (`PilotHeadsFor`).
- **The Use.** The door step Uses the door from where she stands (`StepDoors`), and from where a walk begins when the door is already in
  reach: Renald's door is used from his counter. The server turns her to the door and opens it after the time it estimates for that turn
  (`Player_Move.cs` CreateMoveToChain, `Creature_Navigation.cs` Rotate), and `Door.Open` makes it Ethereal at once. The runner yields
  while the server turns her, as for any server movement.
- **Beyond it.** The walk on is planned once the door is open, from where she stands, through the doorway: an open door's leaf is passed
  and not met (`PilotRequest.OpenDoors`). A door found open is run through with no stop.
- **A stretch the pilot leaves** is left to the next door only (`_pilotGaveUpDoor`): past it the pilot plans again.

A plan that cannot be made, or that ends out of the door's reach, is the doorway rules' as before: the stand-off 1.3 m before the
doorway, the Use, the wait.

The shop walks' bench (`HoltburgShopWalksDatTests`: six walks of a shopping trip in Holtburg through the town's 23 doors, and sprint
20's walk out of Renald's open door; 800 m and 11 doors opened). Its door feed is the server's side of a Use as ACE makes it: her own
turn for the TurnToObject, then 0.1 s to the open door, which gives the doorway rules waits of 0.6 to 1.3 s where the fresh run's 125
live waits had a median of 0.53 s and a 95th percentile of 1.0 s. Measured 2026-11-25:

| Run skill | The doorway rules: run s, stops mid-walk, wall touches | The pilot at doors | Steps piloted |
|---|---|---|---|
| 60 | 159.5 s, 7, 1 | 146.5 s, 2, 0 | 97 % |
| 150 | 133.2 s, 10, 2 | 111.1 s, 0, 0 | 97 % |
| 230 | 121.5 s, 10, 3 | 105.4 s, 3, 0 | 96 % |

No route of the trip is left to the other steerings. A change of a few centimetres in where she stops moves a trip's time by up to 3 %
(the same code gave 142.4 to 146.5 s at Run 60 across four such changes), so a difference smaller than that is not a result. With the
doors given an apartment door's 0.5 m reach, all 11 are Used from inside it (117.6 s at Run 150). On the doorway rules a door costs 3.5 s
at Run 150 (the first 4 m out of a shop take 3.4 to 4.2 s where 4 m of open ground take 0.45 s). `VillaPortalWalkDatTests` walks the
villa's house-portal walk (the recall spot to the house portal, through the yard's gate and three doors) both ways at Run 158, 186 and
the cap, the gate shut and open: 29.1 to 37.2 s with 0 to 2 stuck rungs on the doorway rules, 17.7 to 25.7 s with none with the pilot
at doors (that rig's doors open 0.6 s after a Use, and its plans are made in the step).

**Outdoor portal approaches.** At Coral Caves (portal 31326 in `0x4AF00015`) the point three metres
before the portal can land on a blocked tile. When a walk keeps clear of its own outdoor portal and
ends within 3.1 m of it, a blocked staging point may move up to 3 m to an open node. The final walk
still targets the portal itself at its normal use range.

The return drop is 3.27 m from the nearest open node. If the usual start search fails on a static
over water outside buildings, this staging walk can plan from an unscarred open node within 3.5 m
and half a metre of map height. The body starts at the actual drop and still has to walk out under
collision. `WayInLegDatTests` exercises both legs from the south and three portal drops.

**A spot against a wall** (`PilotShortArriveMetres`, 0.35 m; `PilotShortArrivals`). A plan ends `StoppedShort` when she rests near the
spot and no clean step from there reaches it: the spot stands nearer a wall than her body is wide (the Town Network's portal fronts,
0.45 m from their walls). The run then ends where the plan rests, when that is within the goal's stop tolerance and 0.35 m of the spot.
For a full point goal, when the direct walk from rest would hit a wall, the simulator also probes angled steps
during the same turn. A step inside the ordinary arrival radius wins. If no heading can reach it cleanly, the
runner may use a simulated clear stop within the existing 0.35 m allowance on that floor. Door and object
approaches keep their own required distance. The Town Network tests include a diagonal approach reproduced
from the position and facing after a 600 ms frame stall.

Before, the other steerings took the last decimetres and pressed her into the wall. On the walk bench (2026-11-25, against master
370f8b1b): hops 266.0 to 264.9 s, stops 14 to 9; hops with the seek 296.0 to 289.8 s, wall touches 9 to 4; hops that end by a use
269.9 to 266.9 s, wall touches 6 to 2; 14 legs changed and none is worse; the hubs and the dungeon tours are the same leg for leg.

**Who has it.** The journeys' walks in the game (`GodotJourneyRunnerHost`, with the thinking thread and the steady step) and headless
(`HeadlessBody`), the world walk's rooms verb (`--pilot`), and the walk bench's `-pilot`, hop and fight sets. The fight's walk in the
autopilot's game (`GameFightWalk`, made by `GodotJourneyRunnerHost.FightWalk`) has it as the journeys' walks do, through the host's
`PilotOptions`: the same pilot, thinking thread and door switch. A leg the fight cancels releases its keys (`NavRunner.Cancel`), and the
next leg's plan is made from where she then stands or coasts. Its pilot's plan keeps only the walk waiting, so the fight decides while it is
made (docs/thinking-thread.md, "The fight goes on while its walk's pilot plans"). The headless fight walk (`GroundWalk`) and the fight and death leg runners
outside the autopilot keep the steerings before it (`TODO(pilot-fight-walks)`).

**Any run speed.** ACE's run rate goes from 1.0 at Run 0 to 3.2 under Run 800 and is 4.5 from 800 (`MovementSystem.GetRunRate`). The
bench's fight sets (`fights-pred`, `fights-pilot`: every dungeon tour, each leg cancelled after 4 s, the next begun after 2 s standing or
in the next step) take `LIFESTONE_WALK_BENCH_RUN_SKILL`, and `GroundRulesTests.The_game_fight_walk_runs_its_legs_on_the_hosts_ghost_pilot`
runs the game's fight walk at Run 10, 100, 230, 500 and 800. The numbers are in docs/session-log.md section 197.

**Measured** (the walk bench, 2026-11-23, Debug, the plans made in the step; the old column is the predictive steering on the same legs.
The old steerings end a leg as she enters the arrival radius, still moving; the pilot's legs end with her standing on the spot):

| Set | Old | Pilot |
|---|---|---|
| Hubs, 40 legs | 0 rungs, 0 replans, 38 wall touches, 1,560 keys, 170 stops mid-walk, 680.0 s | 0, 0, 0 wall touches, 856 keys, 10 stops, 585.1 s; all 40 piloted to the end |
| Dungeon tours, 997 legs | 4 not arrived, 0 rungs, 10 replans, 114 wall touches, 17,676 keys, 1,314 stops, 5,207.0 s | the same 4 (no route), 0 rungs, 9 replans (the 9 jumps' own, `why=jumped`), 13 wall touches (all on the 9 jump legs), 11,042 keys, 102 stops, 4,839.5 s; 987 piloted to the end, the other 6 are jump legs |
| Hop fronts, 28 legs | 2 not arrived, 24 wall touches, 892 keys, 325.5 s | the same 2 (no route), 7 wall touches, 572 keys, 274.3 s; 19 of 26 piloted to the end |
| Hops with the seek | 2 rungs, 1 replan, 42 wall touches | 0, 0, 15 |
| Hops that end by a use | 27 wall touches | 9 |
| The world walk's rooms, 60,788 legs (the ordinary steering before) | 60,671 clean | 60,717 clean: 49 legs fixed, 3 newly not clean |

No leg of the hubs, the dungeons or the hops is worse than before, and the body was where the plan put it after every one of 132,548
physics steps. The rooms' three are one leg in three copies of a landblock (0x0015 to 0x0017, 01CC to 01C8: arrived after one rung). The
pilot does not take it (its plan met something on two steps of a turn in place) and the other steerings walk it as before, but from
another physics step: two frames into the leg her heading is 2.86 degrees where it was 0.00 (`--trace-leg`, the pilot on against off).
Of the rooms' 71 legs still not clean, 38 are routes the physics refuses and 33 are legs the pilot leaves to the other steerings, which
climb rungs as before. Planning took 5.0 s of wall time for the 40 hub legs and 30.0 s for the 997 dungeon legs. `GhostPilotDatTests`
prove the steady step, the thinking thread and the arrival offline: frames of 12 to 22 ms, 0 steps off the plan with the steady step and 4
without; she rests 0.04 m from the spot and does not move after the run ends, where the run the other steerings finish rests 0.84 m away
and glides 1.26 m after it.

Since (2026-11-25, the turn in place's strict rules and the opening coast; the record is docs/session-log.md section 197): hops 266.0 s
with 2 wall touches, hops with the seek 9 wall touches, hops that end by a use 6; the rooms 60,724 clean; and at Run 15 and Run 100 on
the steady step all 40 hub legs are piloted, where 4 and 3 were left.

**Live** (Qwinnie, 30 minutes, 2026-11-23, on the merge before the leash and the long frames were handled; the record is docs/session-log.md
section 197): 54 of 56 walks arrived (the two others had no route). The pilot played 11 short walks to their ends, 516 steps with 5
differences, and left 45 routes: 17 for the leash, 10 that began on the run, 6 with no clean turn in place, 2 that ended running. With the
leash and the long frames handled it is not proved live yet.

**A goal that is a person** (`NavRunner.PilotObjectStop`). A route to an object goal ends at the object, so a plan to its end walks into the
body it is going to, meets it, and is not played at all: the other steerings then walk the whole stretch. The pilot's line now ends at the
first point of the route's last stretch from which the object is within the goal's range less 0.3 m, and the plan stops there, as it does
before a door. Her rest is inside the range, and the run's own arrival (`ObjectInReach`) ends the walk. The writ's walk to the Agent of the
Arcanum in Holtburg, past the wedding planner who stands 2.9 m from him, is the test (`HoltburgShopWalksDatTests`).

The writ hand-in requests `TravelRequest.WalkIndoors`. She runs to the hall, then uses the client's walk pace in its rooms.
Inside, she lines up for the narrow turns and checks any shortcut against the people in the hall. The server takes over
the last steps once the line to the Agent is clear and she is within reach.

**The server's walk for the last metres to a person** (`TravelRequest.UseReach`, `NavUseTarget.MaxMetres`, `NavRunner.TryHandOver`). ACE
answers a Use, a Give or a PickUp from beyond the use radius with its own straight walk to the object (`Player_Move.cs`
`CreateMoveToChain` @95ef426d), and the quest and house stations already send that act from up to `QuestStepLeg.UseReachMetres` (5 m). A
walk whose caller names that reach now ends inside it as soon as the hub walk's hand-over would: a straight line on one floor, clear of
walls and door frames at her width, with no closed door on it and no hostile creature near (docs/session.md section 151.6, which also holds a
portal hop's own rule of its front's side). It is the same
check, with one more refusal for every hand-over, a portal's too: `bystander:<name>`, a body of the feed other than the target nearer
the line than her radius and its own. The server's walk is straight and the line's sweep passes people. The callers that name the reach
are `HouseLeg.Meet` for a walk that ends in a Use (the writ's Agent, a guardian, a chest), `QuestStepLeg.WalkTo` at the use range and the
quest station's go step to a person in view. A vendor's walk is left as it is: it ends at the vendor's own use radius, 3 to 5 m out.
Indoors only, as the hub walk's.

**Not built** (each named where it is left):

- `TODO(pilot-fight-walks)`, what is left of it: the headless fight walk and the fight and death leg runners outside the autopilot.
- `TODO(pilot-object-goals)`, what is left of it: a portal is touched from further off than a rest inside a seek's range (its touch is
  1.84 m, the seek's range 2 m), so a plan to a portal still meets it and is left to the other steerings. Without the pilot at doors the
  last 8 m before a building's door are the other steerings' too.
- `TODO(pilot-doors)`, what is left of it: the walk beyond a door is planned after it opens, not while she waits for it (when the door
  opens is not known, and a plan cannot be joined later than its lead: her first step of a turn in place is not the same from one
  standing step to the next); and a bend of 90 degrees inside a small room (Renald's counter, 1.3 m in from his door and 1.35 m to the
  side) is run to, stopped at and turned in place, 1.2 s each time. Stopping so that the coast ends at such a bend was tried twice and
  changed no trip's time by more than the bench's own scatter. A stop before a door that rests her against the room's wall leaves the
  pilot no heading from there (Brighteyes' room on the way out at Run 230, `BrighteyesWalkDatTests`): the other steerings walk the rest.
- `TODO(pilot-stall-finish)`: a body knocked off its plan in mid-run is planned again on the run, but of 14 stall times tried on one
  dungeon walk (`GhostPilotLiveDatTests`, a 0.6 s stall at frames 110 to 340) four do not end clean. At three the plan made again runs
  past the walk's last bend, rests against a wall 1.6 m from the spot and stops short there, and the other steerings, finishing, touch a
  wall once or twice. At one the keys she holds meet something inside the plan's lead.
- A pit or a plate on a hunting ground stays the jump driver's (`NavRunner.Jumps.cs`); a hunting ground's walk is given no leg (below, "The live walk's legs"). `PilotWeenie` counts any jump question a walk's ghost asks (0 in every plan).
- `TODO(maps-floorless-walks)`: the room graph joins a shaft's air by a doorway (the Lower Reservoir's 0x02ED011F to 0x02ED011B), and a walk into it falls. A dungeon's leg out of such a cell is given to no walk and taken by no route (its start is where no walk stands her), but the doorway itself stays a walk of the graph and of the maps.
- What moves is frozen in the mirror at the plan's start: a creature that walks onto the route, a door, a server correction show as a
  difference at the step they happen, and the plan is made again from there.

### Jump and drop legs

A leg of a route that is no walk (`PilotLegs`, `Movement/Wayfinding/PilotLegs.cs`) is planned key by key on the ghost of her body before the
first key, as the pilot plans a walk, then played on the body with each physics step's place checked against the plan's (1 mm, 0.05
degrees). It is walked only when the body ends at rest in the far room: on its floor's height within the step-up for a jump, a step or a
leap, anywhere on the far room's floor below the brink for a drop. The plan says of each step whether she runs or walks, and the run key is
up or down for it as the character's run-by-default option has it (`IRunByDefaultSource`; retail's default options have it on, and a held
key then walks). The keys are a player's: forward, the turn keys, the run key and the jump key, whose press charges the bar (`ClientCombatSystem::CommenceJump`, 11.6096 0x0056BCD0, `PlayerMovementController.CommenceJump`)
and whose release jumps with the bar's level (`ClientCombatSystem::DoJump`, 0x0056BE50). A walking or running body is held at a brink by
retail's edge slide (`CTransition::edge_slide`, 0x0050BEA0), and a jump leaves with the motion's state velocity
(`CMotionInterp::get_leave_ground_velocity`, 0x00528CD0), so a body held at the brink with run forward down jumps at its run's speed.

- **The turn.** She starts where the walk before left her. When she does not face the leg's direction within 3 degrees
  (`NavRunner.JumpAlignDegrees`), the turn key is held on the ghost until a fork of it, let go and come to rest, faces it, and the turn
  is left to end.
- **A running jump** (a pit: run-up, brink and landing, `PitJump`). Refused before a key when her full-bar flight (`JumpReach`, her
  Run and Jump) is shorter than the pit's need (`leg-reach`, both numbers named). Run forward and the jump key go down together; every
  step from her reaching the brink (within `NavRunner.JumpReleaseMetres`, or held there by the edge slide) to 8 steps past a full bar is a
  release, each tried on a fork; the fullest bar whose flight comes to rest in the far room is the plan's. A full bar that flies past the
  far room is let go earlier: Qwinnie's 21.31 m flight over Crater Caves' 10.92 m pit lands at bar 0.63.
- **A sill jump** (`PilotLeg.LateCharge`; [dungeon-maps.md](dungeon-maps.md), "From sill to sill"). A higher jump strikes the wall over a low
  doorway, and a bar that fills from the first step is as full as the run-up is long. So she runs forward alone, and every step from the
  brink until the edge slide holds her is a release after the jump key was down for 1 to 5 physics steps. The middle one of the first
  three holds in a row that land is the plan's, else the first that lands; when none does, the key goes down with the first step as above.
  Over the Carved Cave's shaft holds of 1 to 3 steps land from the planks at Run 182 to 297. With the key down from the first step 11 of
  27 walks were refused at that brink (nine places beside the chest before it, at Run 182, 206 and 297), and none with the late key.
  A walk that finds the jump refused from the leg's start plans it again from 0.4 and 0.8 m nearer and farther along the line
  (`PilotLegs.PlanWhereSheStands`): the turn rests up to 3 degrees off the line, and from some places the run-up then strikes a jamb. Of
  480 rests round the shaft's two starts 6 were refused at Run 166 and Jump 240, 25 at Run 249 and Jump 347, and none with the other starts.
- **A standing jump** (over pressure plates, `PlateJumps`): the jump key alone at rest, then run forward held (the standing long jump),
  let go at each bar from full down; the first whose first touch of the ground is past the plates' far walls and that comes to rest
  in the far room.
- **A drop** (a hop off a brink: a walking body cannot step off one). For each heading (the leg's own, then 30 and 60 degrees to either
  side: a narrow ledge below is landed on along its length) and a walk, then a run: forward held until the edge slide holds her, then a
  hop at each bar from the lowest; the first that comes to rest on the floor below is the plan's. A **leap** is a drop-kind leg that
  must land across a gap at the brink's own height.
- **A step** (a doorway the room graph does not walk onto ground at the sill's height): forward held at a walk, let go on the first step
  whose coast, run on a fork, rests on the far floor within 1 m of the landing.
- **The fall.** Each leg records its flight (from leaving the ground to its first touch), its fall (the highest point to the rest), the
  landing speed (the larger of the body's own fastest fall and a fall from rest of that height) and ACE's falling damage for it
  (`FallingDamage.AtSpeed`, `Player.HandleFallingDamage`, Player_Move.cs:247-276 @95ef426d): none under 15.75 m/s, a fall of 12.65 m.

**The live walk's legs** (`NavRunner.Legs.cs`). A room graph may be given legs (`RoomGraph.Legs`): each a one-way edge from its room to its far
room, walked to its start; the route's start waypoint carries it (`NavWaypoint.Leg`) and the route check does not sample the step to its
landing. A plan takes a leg only when no walk reaches the goal (`RoomGraph.Plan` searches without them first), so a walk that reached its goal
before is the same walk.

- **Who gets them.** A journey's walk in a dungeon that is no hunting ground (a quest's, a house errand's: `JourneyLegPlanner.GiveDungeonLegs`):
  the indoor-outdoor source over one landblock's rooms, both ends rooms of it and neither a building's (`BuildingCells`). Its graph is given a
  `RoomGraph.LegSource`, asked at the first plan that finds no walk: the landblock's ways that are no walk as the maps search them (the pits' jumps,
  the drops, steps and leaps, the jumps up and across: [dungeon-maps.md](dungeon-maps.md)), each played by her body at her Run and Jump then, buffs
  counted (`DungeonLegs`, `MapWayLegs`, a body of its own a proof at no load). A way her body walks is a leg; one it refuses is not offered. The
  leg's log line names the legs given, and the line `dungeon legs: worked out` the ways, the legs and the time: the Lower Reservoir's 28 ways, 26
  walked at Run 322 and Jump 352 and 22 at Run 10 and Jump 10, in 3.1 s on the thread that plans (`DungeonLegsDatTests`).
- **A building's legs** (`--building-legs`, off by default: `JourneyLegPlanner.GiveBuildingLegs`, `BuildingLegsFor`). A walk to a room of a building (`BuildingCells.BuildingOf`: the rooms the cell portals join to
  that building's doors), from the land or from a room of the same building, over the indoor-outdoor source of one landblock's rooms. Its graph is given a `RoomGraph.LegSource` that works out, at the first plan that finds no
  walk, the ways in from the land through the building's openings and the maps' ways between its rooms ([dungeon-maps.md](dungeon-maps.md), "Ways in from the land"), each proved by a body of her Run and Jump in a world of
  the landblock with the server objects that stood in it when the walk began (`JourneyLegPlanner.StandingObjects`: every placed object with a Setup that is neither a creature nor a player; `DungeonLegs.ForBuilding`). The
  line `building legs: worked out` names each leg given, with its start and landing. A leg from the land starts in an outdoor cell: when the outdoor planner and the doorway lanes find no walk to the goal's room, the
  indoor-outdoor source plans the cheapest whole walk by one (`IndoorOutdoorPathSource.PlanByLandLeg`: the outdoor route to its start, the leg, then the rooms from where it lands). With the option off no source is given,
  and the walk is planned as before.
- **Who does not.** A hunting ground's walk is planned over the ground's own graph (`RoomPathSource`), never given a leg nor a source of them, and its
  walks are as before (`DungeonLegsDatTests`: the Holtburg Redoubt's walk, and a Holtburg shop's, take none and read no skill).
- **The walk to the start.** The walk hands a leg over within `NavRunner.JumpTriggerMetres` (1.5 m) of its start; the plan walks her to within
  `PilotLegs.ApproachMetres` (0.2 m) of it first on the ghost (the turn in place, then forward at a walk let go on the first step whose coast rests
  there), since a jump through a narrow opening is made from its start alone. A start the walk does not come to rest at (a placement that settles off
  it) is begun from where she stands.
- **A chain.** A jump that lands on a ledge above the far room's floor (a window's sill) carries the hop off it (`PilotLeg.Then`): both are planned on
  one ghost and played as one plan, and the far room is the hop's. The fall is measured each landing on its own.

Check, act, check:

- **Before.** Within `NavRunner.JumpTriggerMetres` of the start she lets every key go and comes to rest (`LegSettleSeconds`, 3 s, else
  `leg-settle`). A hostile creature whose awareness disc holds her on her storey refuses the leg before a key (`leg-in-a-fight`): no jump is taken
  in a fight, and the fight's rule comes first. One that fight left standing (`WalkAwareness.RunPast`) refuses no leg of the same walk. Her position, facing, Run and Jump (`JumpReachMetres`) and health (`NavRunnerOptions.Health`, the
  journeys' hosts read the session's vitals) are read and logged. The plan is made on the game thread on ghosts of her live weenie in the pilot's
  mirror (`PilotLegs.PlanWhereSheStands`; the walk pilot's frozen `PilotWeenie` answers no jump). A fall that does damage is not taken with her health unknown
  (`leg-health-unknown`) or when it would leave her under `SpotRanking.FallHealthShare` of it (`leg-fall-health`).
- **The plan's line** (`leg: planned on her ghost`): her heading and the take-off's, the bar, whether she runs, the flight, the fall, the landing
  speed, the planned falling damage and where the plan rests.
- **Act.** The plan's keys one physics step at a time through the player's keys (`ChargeJump` and `Jump` for the jump key), each step's place
  checked (1 mm, 0.05 degrees). A step off the plan lets every key go (a charging bar is dropped, never released) and she is judged where she rests.
  The jump bar is read at the host's frame time and the ghost's at its physics step, so a flight may differ from the plan by a millimetre; the
  landing line says whether a difference came on the ground (`off_plan_on_ground`).
- **After.** She rests (`LegLandSeconds`, 6 s) in the far room on its floor (`PilotLegs.RestsInFarRoom`), else the leg is missed. Her health is read
  `LegHealthWatchSeconds` (2 s) after the landing, or at the run's end when that comes first, against the planned damage; a loss over it is logged
  as a finding.
- **A miss** (refused on the ghost, or resting elsewhere): one recovery. The leg is refused for the rest of the run (`RoomGraph.RefuseLeg`) and the
  walk planned again from where she is; with no way on from there, or on a second miss in the run, the run ends `leg-missed` with the cell named.
  The leg is never tried again. A pause during a leg's keys or its landing is logged, and `JumpCommitted` and `JumpInFlight` hold for a leg as for
  a jump.

`LiveLegsDatTests` prove it on the offline rig over the Lower Reservoir: a leg reached, a leg missed in mid-air (her velocity stopped by a
correction) and the walk planned again from the shaft's floor by the drop to the golem, the same miss with no way on stopped by name, and a leg
refused with a placed Magma Golem's awareness on her.

A refusal is named: `leg-reach`, `leg-no-stand`, `leg-turn`, `leg-run-up`, `leg-off-the-brink`, `leg-no-landing`, `leg-step-held`,
`leg-step-missed`, `leg-off-plan`, and for the body's end `leg-in-the-air`, `leg-elsewhere`, `leg-off-the-floor`. The route check proves
every such way of a walk with her body (docs/dungeon-fit.md, "Routes"); `PilotLegsDatTests` prove a pit jumped, a pit too wide refused
with its numbers, a turned start, a drop's falling damage counted, a drop not climbed back, and Tenkarrdun Foundry's trap corridor.

## The creature layer (nav-creature-avoid)

The owner's ruling, 2026-10-24: the characters seemed unaware of the enemies and ran right into them. `NavCreatures`
(`Movement/Wayfinding/NavCreatures.cs`) is a run's own layer of the hostile creatures the client sees, refreshed as they move
and never written into a tile (as the scars are not).

- **Which creatures.** `HostileCreatureFeed` reads the session's object table: the creature item type (0x10), the attackable
  bit (0x10), neither the player (0x8) nor the vendor (0x200) bit, a position, and not known dead. That is the radar's red blip
  and the census's creature. The run's own goal creature (a hunt's seek names it as the object goal) is left out, so the hunt
  still walks to its target. ACE alerts only an idle creature without a move-exclude tolerance (`AlertMonster`,
  Creature_Combat.cs:1121-1151); the client sees neither, so every hostile creature counts.
- **The disc.** ACE @95ef426d wakes a monster when the player comes within its `VisualAwarenessRange` (`Player.CheckMonsters`,
  Player_Monster.cs:17-31, as the player moves), measured between the two cylinders (`get_distance_sq_to_object(obj, true)`,
  PhysicsObj.cs:2519) and scaled by `mob_awareness_range` (1.0; the bundled shard's row is 1). The client is not sent the
  property, so `CreatureAwareness` pins it for the 74 classes of the two hunt grounds' tables (a read-only SELECT of the
  bundled world database, 2026-10-24: 8 m for a Blood Shreth to 35 m for a Shadow Wisp, every one of them set). Any other
  creature takes ACE's default, 18 m (`VisualAwarenessRange_Default`, Monster_Awareness.cs:377, "the most common value from
  retail"). The disc's radius is the awareness plus the player's 0.48 m plus the creature's own radius. Its radius is the creature's Setup radius (retail `CSetup::radius`) times its scale (the physics description's ObjScale), as the physics object's is (`HostileCreatureFeed.SetupRadii(dats)`, cached per Setup). A creature whose Setup cannot be read is assumed 1 m, logged once; a host that gives the feed no Setup lookup logs one warning and every aggro disc assumes 1 m (every host passes one; section 52).
  **The kind's own range** (M6 16 E1f, docs/automation-engine.md E1). The bestiary's behaviour table holds every creature kind's own
  `VisualAwarenessRange` from the world database. Of the 47 kinds the ground profiles name, 37 have a range that is not the 18 m
  they are read at: 30 notice farther (to 30 m) and 7 less far (`CreatureBehaviourTests`). `--walk-awareness=pinned|own` (read by the
  session, listed with the autopilot's options; default `own` since M6 16 Q3) says which range the disc uses: the kind's own, or the pinned one, as above
  (`Bestiary.OwnAwarenessMetres`: the table's range times `mob_awareness_range`; the pin, else the default, for a weenie class
  the tables do not hold; the belt's three cattle are rows from M6 16 E1e on, and their pin is the table's 22 m). The setting and its report are the session's `WalkAwareness`, on the object table
  every feed is built over. In both modes it decides nothing and reports: once a session for each kind seen whose two ranges
  differ, `awareness-shadow: <name> (class N): the walk keeps R1 m, its own range gives R2 m`; and, for a travel leg's guarded
  walk, once at its end when the layer saw a creature inside its own disc and outside the pinned one,
  `awareness-shadow: the <leg> leg to <label>: <n> creature(s) passed inside their own range and outside the pinned radius, <m>
  of them among her attackers; closest ... mode= passed= attackers= closest_m= session_legs= session_passed= session_attackers=`
  (the attackers are the run past's own read of the leg's attack watch). A larger disc is the same rule with a bigger number
  (`WalkAwarenessTests`): the route goes farther round it in open ground, a creature in the only gap costs more and is still
  passed, and no plan fails or waits for it.
- **The cost.** The planner stamps the layer per plan (`PathPlanner.Creatures`, which the runner sets at each plan). A step into
  a disc costs 1 more a metre at its edge, rising linearly to 5 at the creature, and overlapping discs add. Going round a disc
  in open ground is at most pi/2 of the chord, so the planner always goes round when it can, and a creature in a gap costs the
  route but never fails it. A pulled or straightened segment never crosses more of the layer than the node path between its
  ends (0.5 m of slack), and the runner's straight lines obey the same rule. Every weight is Lifestone's own.
- **Moving creatures.** With a feed (both hosts: `HeadlessBody.NewRunner`, `GodotJourneyRunnerHost.NewRunner`), the runner
  refreshes the layer every 0.5 s within 120 m. It replans, at most once every 2 s, when a creature the last plan did not know
  there (new, or moved over 3 m) has a disc that meets the route's next 60 m. A creature whose disc already holds the body is not
  a reason: it has noticed the body.
- **Indoors** (nav-creatures-indoor, closed in M5 item 2). Over a room source the runner refreshes the layer as outdoors (0.5 s within 120 m), gives it to the room graph at each plan, and replans for a creature walking onto the route ahead (at most once every 2 s); the goal's own creature is left out. Indoors, going round is another doorway sequence, taken when its extra length is less than the exposure it saves. Measured on the den's dats: the leg 0x0320 to 0x0303 with a creature of the default 18 m awareness in 0x0308 goes round through 0x031B to 0x0300 (28.2 m, 2 turns, 0 rungs), the creature's centre never nearer than 6.0 m.
- **NPC bodies** (M6 4 W2, closes `m6-npc-in-door-lane`). The creature layer counts hostile creatures only, and the confirmer checks the fixed world only, so a plan ran through an NPC's body: live (M6 item 1's climb 3) the walks to Holtburg's Life and Creature apprentices stuck 5.5 m before the front door 0x7A9B3005 against the Scrivener of Item Magic 0x7A9B301B, 0.96 m from her centre. `NpcBodyFeed` (`Movement/Wayfinding/NpcBodyFeed.cs`) reads the object table's other creatures: the creature item type, placed, not a player, not ethereal (PhysicsState 0x4), not known dead, and not hostile by `HostileCreatureFeed.IsHostile` (not attackable, or a vendor). Each is a `NavBody`: its centre, its own radius (its Setup's radius times its scale, `HostileCreatureFeed.SetupRadii`; 1 m logged once when unread), its height, and whether it stands outdoors. With `NavRunner.BodyFeed` set (both journey hosts: `GodotJourneyRunnerHost.NewRunner`, `HeadlessJourneyRunnerHost`'s leg body) and a lattice, each plan (`NpcBodies`): (1) reads the bodies within max(120 m, the goal's distance plus 30 m), leaving out the request's own object (a walk to an NPC still reaches her), a body whose disc holds the goal point (the walk ends at its stand), a body in a room (`TODO(m6-npc-indoor-bodies)`, logged once a run) and a body more than 1.5 m over or under the lattice's ground at its feet (a balcony over a street); (2) stamps those within 30 m of the straight line to the goal as blocked discs on the run's scars (`NavScars.SetBodies`: never expired, replaced whole at each plan; the timed scars' `All`, `LiveCount` and `Expire` do not count them): the walker's 0.48 m plus the body's own radius (1.16 m for the human Setup 0x02000001, radius 0.68); (3) checks the path against every body read: a path segment that starts outdoors and passes a body's disc by more than 0.2 m (`MeetSlackMetres`: the Setup's bounding radius over the human cylinder's 0.48) meets it, unless the start stands inside that disc. A step meets a body only where the two share a height (`NpcBodies.SharesHeight`, the one rule for the plan's check, the room graph's walls and the runner's look ahead): over the part of the step inside the disc, the walker from her feet up 1.84 m (`WalkerHeightMetres`, `CSetup::height` of the human Setup) and the body from its feet up its Setup's height times its scale (`NavBody.Height`; the band 1.5 m stands in for both when unread) overlap, as retail and ACE collide the two shapes in three dimensions (`CPhysicsObj::FindObjCollisions`, 11.6096 0x0050FB20; ACE `PhysicsObj.cs:381-412` @95ef426d). So a ramp's step over a townsperson on the floor below passes him: Silencia's tower spiral runs 3.2 m and more over Caleb Jinor the Healer's feet (landblock_instance 0x790D000B at (57.72, 108.43, 282.005) in 0x90D00100). Measured on the dats (`TownNetworkWalkDatTests.A_body_climbs_the_tower_past_the_townspeople_on_its_floor_under_the_spiral`, the floor's three townspeople in the walker's physics and on the plan): every flight from the door to the roof's rim arrives in one plan with no rung. A body met and not stamped stamps the bodies within 30 m of the path and plans again (at most 3 plans); (4) a body the plan cannot go round (met though stamped: a doorway lane, a gap narrower than the body and its disc; or a plan the bodies closed whose plan without them meets it) is waited for 3 s (`LaneWaitSeconds`) with every key released, then planned once more (`why=npc-in-lane`); still there, the run ends Blocked `no path: npc-in-lane:0x<guid>: ...` naming her, her place and her disc. The walker never pushes. The bodies are read at each plan only: an NPC who walks onto the route after it is met by the stuck ladder, as before. Each plan with bodies near logs one line (`seen= stamped= at_goal= off_level= indoor= plans=`). Measured on the dats (`HoltburgScrivenerWalkDatTests`, her body standing in the walker's physics as a server object at her landblock_instance point): without the bodies the walk to the Life apprentice's stop sticks against her 0.96 m from her centre (3 plans, 12 rungs, Blocked, as live); with them it is one plan round her (nearest 1.05 m, her disc 1.16 m), arriving 1.97 m from the Life apprentice. A creature whose Setup the lookup cannot read is not a body (the physics has no shape for it): it is logged once as `npc-setup-unread` (the npc, its guid and Setup), and no lookup, or no Setup id, keeps the 1 m disc and its warning (M6 4 f3: Holtburg's creature-typed 'Bottle', ACE weenie 40526). Tests: `NpcBodyTests`. The fight walks (`FightWalk`, `GameFightWalk`) and the wayfind scenario's legs set the feed too (M6 4 w6a).

- **The storey band** (M5 item 2, fix F2; review 2-R6). A creature has a height, `NavCreature.Z`: its feet's z in the landblock's frame, NaN when unknown (a creature of unknown height counts at every height). Indoors a creature counts for a route only within half a storey of the route's height: `NavCreatures.StoreyBandMetres` (3 m) either side, half of `StoreyHeightMetres` (6 m, the stacked storeys of the den and the Tusker Temple), so a creature a storey above or below costs nothing and never forces a replan (`NavCreatures.SameStorey`). `RoomGraph.Exposure` and `CostAt(Vector2, float, uint)` apply the band at each sample's height, interpolated along a ramp, so a ramp's lower end sees a creature on the lower storey. The replan test (`NavRunner.RouteMeets`) applies it to a segment between two indoor waypoints; any other segment, outdoor or the doorway between, keeps the flat disc. Outdoors nothing changes: `PathPlanner` and `CanRunStraightTo` use the overloads that take no height. Not changed: `NavCreatures.Nearest` and the report-only `creature_min_m` still measure in 2D, and `Refresh` and `Fill` still list the creatures of every storey (`creatures_max` counts them). The band is Lifestone's own soft-cost choice, not ACE's: ACE measures awareness between the two cylinders in three dimensions (`PhysicsObj.cs:2519` @95ef426d), so by ACE's arithmetic a creature 6 m below an 18 m awareness would notice through the floor. It stays UNCERTAIN until the live turns-per-metre measure says whether it helps. Tests: `IndoorCreatureLayerTests.The_room_graph_costs_a_creature_only_on_the_routes_storey`, `IndoorCreatureLayerTests.The_exposure_of_a_walk_counts_the_creatures_within_the_band_at_each_samples_height` (with a ramp), `IndoorCreatureLayerTests.The_runner_replans_for_a_creature_on_the_routes_storey_not_for_one_above_or_below`, `NavCreatureTests.The_feed_gives_each_creature_its_height_for_a_room_routes_storey_band`.

Tests: `IndoorCreatureLayerTests` (no layer: today's plans; a route round a creature; a creature in the only doorway; the goal creature left out; one replan over the rooms; a warm indoor runner with a layer allocating nothing), `IndoorCreatureLayerDatTests` (the den leg round a tusker; the Setup radii from the dats), `IndoorSteeringTests` and `IndoorSteeringDatTests` (the corridor with a bend, the leaning plazas at lean 0.3, the den's legs), `NavCreatureTests`: the cost, a route going round a creature it would have crossed, the goal creature left out, a creature in
the only gap, the feed's rule, the pinned awareness, a creature walking onto the route ahead (one replan, the body outside its disc),
no replan for a creature the plan knew, and a warm runner with a layer allocating nothing a step.

- **The wake reach on a travel leg** (docs/session.md section 200). A travel leg reads the walker's own route
  (`WalkAwareness.Route`, published by `JourneyRunLeg`) against every creature's wake disc with ACE's whole rule: the Tolerance bits
  that keep a creature idle, and the friends a waker calls one hop (`WakeReach`). It logs every creature the route keeps clear of, pulls
  on purpose a group the vitals guard's race says she takes at once, from a spot on the route outside every disc still asleep, and for a
  group she does not take weights its discs on this layer (`NavCreature.Weight`, `WalkAwareness.AvoidWeight` 10, a cost and never a wall)
  so the walker takes another way where one is; with none, it takes the group in pieces. The quest steps' walks read the same
  rule (`WakeReachWalk`). `--travel-aggro=pull|report|off`, default pull.

## The confirmer

`RouteConfirmer` (`Movement/Wayfinding/RouteConfirmer.cs`) checks every path against the collision before the runner presses
a key. Since M5 item 5 F3 it checks the fixed world only (`PhysicsObj.FixedWorldOnly`, `PhysicsWorld.TryFixedGroundZ`): server objects in the player's world (doors, NPCs, creatures) are met by the runner while it walks, not by the planner (docs/session.md §55). Since M6 4 W2 an outdoor NPC's body is on the plan as a blocked disc ("The creature layer", NPC bodies); the confirmer still does not check it. Every metre it asks `PhysicsWorld.TryGroundZ` with the body's foot sphere, from the previous sample's z (the step rule
is `CTransition::step_down`'s 0.6 m up and 0.6 m down window). A miss tries the half sample (a walkable slope steeper than 0.6 m
a metre), then a probe lowered 1.2 m (a ledge up to 1.8 m). Every 2 m it places the player's `Setup`
(`PhysicsObj.SetPosition(Placement)`, the `TryStand` pattern), 0.05 m above the ground found, at most 0.5 m sideways. Outdoor
samples take the land cell under them; indoor segments take the nearer end's cell. The probe body is a non-player-killer
that is never blocked by the player, and it leaves the world after every call. The goal's last `StopTolerance` is not
confirmed (the floor centre of Thelnoth's cellar is not standable, and the body stops 0.4 m short of it).

**Stop points and statics (M5 item 7, `m5-renald-shop-floor`, D120).** A profile's vendor `stop_point` must stand where the confirmer's probes stand: on
the cell's floor through its statics, at the point and over the whole stop tolerance round it, because the body stops anywhere within that ring.
A floor polygon under the point is not enough: Renald's first stop (135.6, 15.8) lay on a floor polygon of his front room 0xA9B4013F among three
barrels (Setup 0x020000A5) beside his counter, and the ground probe refused the sample a metre before it, three plans in a row, while the mage stood
at the lifestone (the soak of 2026-10-29). The stop moved to the clear floor by the door, (133.5, 15.5); `VendorStopConfirmDatTests` (Exhaustive) confirms
the planned leg from the lifestone to every den vendor and the stop ring through the statics, and runs the same check over Holtburg's other vendors.
A vendor's own point is the other case: since item 5 his body stands on it in the player's physics world, where the confirmer does not look (F3),
so a point goal there with the 0.5 m tolerance jams against him and ends stuck (round 10, Thelnoth's cellar). The resupply station's point request
to a same-cell vendor not yet in view stops `ShopLeg.UnseenVendorReachMetres` (1.6 m) short of his point; a vendor in view keeps his object goal.

**Shopping positions.** A saved stop is a candidate. `StationLeg.MeetShop` keeps a good place already in reach, prefers a reachable street window,
and checks each saved counter against the seller's position. `ShopWindow` uses the standing probe and an eye-level sweep. A street window also
needs an open view through the building's rendering portals. When a wall or a floor hides the seller, the walk looks for a clear place on the
seller's level. For a balcony this can be the adjoining upstairs room. The trip can change position once and skips the shop if the live check
still fails. She turns toward the seller before opening. Automated opens, buys and sales recheck sight from the body against streamed collision
and closed doors. `ShopSightDatTests` checks the catalog and `HoltburgScrivenerWalkDatTests` runs the pilot to windows and upstairs stops.

**Cost** (Debug, 2026-10-23): 150 m of flat ground takes 1.35 ms (9 microseconds a metre); Holtburg to the belt, 1,016 m, takes
12.8 ms (12.6 microseconds a metre); the shops, 57 to 164 m, take 1.5 to 7.5 ms. Headless confirms at once (`ConfirmAll`,
`ConfirmBudgetMilliseconds` infinite). Godot confirms in slices (`Continue(budgetMs)`, at least one sample a call); the body
stands while a path is pending.

`SweepViewer` is used only for `InSight` and `WallBetween` (radius 0.3, 1 m above the floor).

**TODO(placement-cell-edge).** A placement whose origin lies exactly on a land cell's edge (x or y a multiple of 24) is
refused (Collided) on flat open ground; 0.1 m off is accepted. The confirmer retries 0.1 m off in x and y, counts the retry
(`PlacementNudges`) and logs the TODO once per path. Traced in the port (the world walk, 2026-11-10): a point on the line is
inside both land cells, the cell search keeps the last one holding it (the west or south one), and a placement without Slide
must end in the cell it was asked for, which the caller took as the east or north one, so it is refused. With Slide it is
placed, in the west or south cell. Whether retail picks the same cell is not checked. The walks' stalls near the lines are
a different cause (steep slivers, `NavFlags.SteepEdge`).

## The headless streamer

Walking a route needs the collision and the navigation map ahead of the body, and the old hunt loaded a fixed 3 x 3 of
landblocks around it. `HeadlessStreamer` (`Movement/Wayfinding/`) replaces that where a route is walked.

- **The corridor.** `CollisionStreamer.SetCorridor(ahead, keepBehind)` takes the landblocks (or cells) in the order of
  travel. They are requested and kept beside the focus 3 x 3, and the streamer's update needs the union of the focus ring,
  the corridor and a trail. A landblock an earlier corridor named and this one does not goes to the trail (the most recently
  dropped first, `keepBehind` long); the others are released like any landblock nothing needs. With no corridor the streamer
  behaves as before. Events: `BlockAttached` and `BlockReleased` (raised only for collision the streamer attached or
  detached), and `Corridor`. The corridor is `AheadLandblocks` = 2 beyond the ring and `KeepBehind` = 1: Lifestone's own values.
  A teleport ends the corridor and the trail (`CollisionStreamer.IsTeleport`: the focus moved more than the one-landblock ring,
  which no walk does between two focus updates; m6-holding-walk, docs/session.md section 192): they named a route from where the
  body was, and sprint run 10's kept 0xEA7B, the Holding's goal tile, through a recall and three hops to the Barracks drop.
- **The hysteresis.** `SetFocus` keeps the old focus while the body is in the edge row or column of the next landblock (one
  land cell). A route hugging a border attached 39 landblocks over a 124 m walk without it, and 9 with it. A diagonal move is
  held only while the body is in the edge on both axes it crossed: held by either, the walk to the Aerlinthe crater stood in
  0xB6EC's north-east cell with the focus still on 0xB7EB, a landblock south-east, and the corridor (which leaves out the ring
  round the body's landblock) named no tile the focus lacked, so the horizon waited 30 s for 0xB6ED and the walk failed.
- **Workers.** The streamer runs over `WorkerPool(2)` and is pumped once a frame on a 4 ms `FrameBudgetScheduler`
  (`Pump()`). A landblock build runs on a worker; the game thread pays only the attach (0.1 to 2 ms measured) and the tile
  attach (5 to 9 ms in Debug). `EnsureNow(cell)` is the synchronous form, used when the body is placed by a teleport and by
  the laps' first ring; the builds run in parallel on the workers and the call waits.
- **Tiles on attach.** After each attach the landblock's `NavTile` is built on a worker with the 8 neighbours attached at that
  moment, and attached to the shared `NavMap` on the pumping thread (`NavMap` is not thread-safe). A landblock that attaches
  later rebuilds every attached neighbour's tile (`TileRebuilds`): its shadows, sea wall, too-steep land near the border and
  statics reaching over all change that tile, and a filter that skipped the tiles it cannot change would risk a stale one. A
  dat test proves that every tile then equals a build with all its attached neighbours. The cost: up to 8 tile builds of a few
  milliseconds each per attach, on the workers; the world walk's long walks took about 35% longer a start, mostly these rebuilds; an attach batch still rebuilds a shared neighbour once per attach, and coalescing them is open. On detach, the tile is detached and its
  build cancelled. The neighbours keep the departed block's shadows until it attaches again: conservative, an obstacle that is
  no longer there is avoided, never walked into.
- **Peaks.** The belt run (1,030 m, 33 attaches, 24 releases) peaked at 12 landblocks and 12 tiles, about 21 MB of managed heap
  above the start (the dat caches included). A collision build takes 15 to 40 ms a landblock on a worker; a tile build 5 to 9
  ms; `NavMap.Attach` 5 to 9 ms. The pump stalled 8 to 12 ms in the run.
- **Long runs** (M6 4 W5). The island's 2,796 m Refuge to Holding run is planned in 8 plans (7 horizon replans, 66 ms in all, 12 ms at most), 2,870 m walked, 380 simulated seconds.
- **Fort Tethana, measured** (M6 4 W1, `GoalTileDatTests`). From the lifestone 0x27800006 with only its 3 x 3 attached, the walk to Zisaha's room 0x24810102 (three landblocks west) is two horizons (to 0x26810001 (0.5, 20.5), then 0x25810004 (0.5, 88.5)), each confirmed, then the whole route in, cells 24810101 24810100 24810102, confirmed; 17 attaches, 8 releases, never more than 9 landblocks.

## The wayfind scenario (the lead's live tool)

```text
dotnet run --project src/Lifestone.Headless -- --scenario=wayfind --to=<cell>[@x,y,z] [--from=<cell>[@x,y,z]] [--wayfind-back] [--account=test-melee|test-archer]
```

One login as the account's fighter (test: Holtburg Hunter; test-melee: Holtburg Brawler; test-archer: Holtburg Archer; a
`--character` is ignored). The start is known: when `--from` is more than 5 m away, one server-mod `place loc` puts the
character there (counted `teleports=1`). The client's own body (`OfflineWalker`) moves on a `HeadlessStreamer` world, with
`Move` bound, a `NavRunner` over `OutdoorPathSource(PathPlanner(map))`, the corridor fed twice a second, a where-am-I at the
start and the end of each leg, then logoff. An end may be indoors (`--to`, `--from`, and the start the back leg runs to). An indoor end needs a position (`--to=0xA9B4013F@x,y,z`; the scenario does not guess a room's floor: `TODO(wayfind-indoor-default)`). The leg's path source is the journeys' own, `JourneyLegPlanner.SourceFor(bodyCell, goalCell, map)`: the outdoor planner when both ends are outdoors, the dungeon ground's room graph when an end is in one, else `IndoorOutdoorPathSource` over the landblock's room graph with its exit route out of a room. The goal is `NavGoal.ToPoint(point, cell)`, with the room as its cell when the end is indoors. A start in a room the graph cannot leave ends the leg Blocked, named `indoor-start-unreachable` (`TODO(room-steps)`: Renald's back room 0xA9B40141); the shop's goal is the front room 0xA9B4013F. A login indoors with no `--from` is no longer refused: the body is placed where the server has it and the leg plans from that cell.

The lines:

- `wayfind leg=out|back ok= route_m= run_s= speed_mps= plans= replans= rungs= blocked= stuck= corrections= where_start_m= where_end_m= where_max_m= settle_s= teleports= landblocks_peak= turns= key_changes_per_min=`
  for each leg. A leg is ok when the runner Arrived, the server sent no correction, and the server's where-am-I agrees within
  0.5 m. Report-only in its first gate.
- `wayfind streamer landblocks_peak= tiles_peak= heap_peak_mb= pump_max_ms= attach_max_ms= tile_build_max_ms= tile_attach_max_ms= attaches= releases= tile_builds= tile_rebuilds= tile_failures= step_gap_max_ms=` (report-only).
- `wayfind done ok= legs=`.

The default limit is 180 s plus, for each leg, 1.5 times the straight line at 4.8 m/s plus 300 s, counted from `--from` or the
Holtburg lifestone; ``--quit-after`` overrides it.

Indoors, measured (the scripted server over the dats, `WayfindScenarioTests.An_indoor_end_is_planned_through_the_room_graph_and_arrived_in_its_room_and_the_back_leg_leaves_by_the_door_M5_2_k1`): the Holtburg lifestone (0xA9B40019, at 84, 7.7, 94) to Renald's front room 0xA9B4013F at its room frame: out 56.2 m in 11.4 s, 0 rungs, 0 corrections, the server's last position on the shop floor (z 94); back with `--wayfind-back` 58.4 m in 14.7 s, 0 rungs, ending outdoors at the lifestone. The scripted body runs at the scenario's run skill (about 4.8 m/s), so its times are slower than the fighters' rate.

## The journeys' planner, the settle gate and the indoor exit (M4 P5b J5b, F1)

A journey's legs on foot go through one planner for both hosts, `JourneyLegPlanner` (`Session/Scenarios/Journey`, in Lifestone.Client): it gives the
goal, the path source (`SourceFor`), arrival, the failure name and whether the body moved. `JourneyRunLeg` runs a leg over `IJourneyLegBody`: the
headless body (`HeadlessBody`, shared with the wayfind scenario) or the play's player. The two hosts differ only in the body and in where collision and
tiles come from (the Godot host feeds the nav tiles from the player's own CollisionStreamer; the headless streamer keeps its external-collision form).

- **The settle gate (Godot).** A leg waits before it plans until the player is present, the body is within 25 m of the server's position, and
  `HeadlessStreamer.IsFocusSettled` holds over the play's CollisionStreamer and tile feeder (`JourneySettleGate`). The wait is at most 120 s, then the leg
  fails `travel:run:not-settled:<cell>: not ready within 120 s (<reason>)`; the reasons are `not-present`, `not-placed:<cell>` and
  `focus-not-settled:<cell>`. A leg's start no longer reports `no-tile` or `start-not-attached`.
- **Failure names match in both hosts:** `travel:run:<state>: <reason>` (interrupted, blocked, arrivedwithoutsight, failed),
  `travel:run:indoor-start-unreachable:<cell>`, `travel:run:moved` and `travel:run:no-path-source` (no den graph). `ArrivedWithoutSight` counts as an
  arrival when the request does not need sight.
- **Object goals are confirmed to their range (F1).** A station's object goal (a vendor, a chest, a portal) is arrived at only when the body is within
  its use range of the object, not at the nearest planned node.
- **The indoor exit route (F1).** A body that starts inside a building leaves by the route the indoor source plans to its door, and only then the
  outdoor planner takes over (`IndoorOutdoorPathSource`). An outdoor point or object goal plans to its landblock id, so `SourceFor` gives the
  indoor-outdoor source over that landblock, which hands a goal with no room to the outdoor planner. A room start and a room goal in two landblocks (M6 4 W1) take both landblocks' rooms (`IndoorOutdoorPathSource(planner, goalCells, startCells)`), with the choice named `indoor-outdoor over two landblocks' rooms: ...` on the leg's line. `indoor-start-other-landblock` now names only a source made for one landblock and asked from another.

- **The rooms' memo and the worker (M6 14 hub plan).** Each leg builds its own source and room graph, and before this every pass through the Town Network
  (0x0007) worked the same doorways and physics probes again: the first walk's plan held the game's thread 7.6 s, then 4.5 s (live 2026-11-16 16:54:52 to
  16:55:04 UTC; measured offline: 1,128 floor detours, 15,592 ground probes and 10,359 straight-step probes a plan; the 34,560-node nav tile took 0.2 s). The
  leg planner keeps one `CellRoutePlanner.Memo` a landblock (`JourneyLegPlanner.RoomsMemoOf`): the doorway tests, the probes and the bare detours, the answers of
  the cells, lean and head slack alone, so a later leg starts from them (a graph that leaves cells out is other cells, with a memo of its own). A walk with kept
  portals reuses the bare detour when none of its steps is refused, else searches again. A host with workers (`IJourneyLegBody.OffThread`, the Godot host's
  pool) works a leg's rooms out on a worker first (`JourneyLegPlanner.RoomsWarmUp`, for a leg from a room to a room of one landblock), logging
  `the leg's rooms are worked out on a worker before it plans` and `... were worked out on a worker ms=`; a server move meanwhile fails the leg
  `travel:run:moved`. The routes are the ones a graph of its own plans (`HubFirstPlanDatTests`). The slow-frame and soak lines now measure the wall time between
  frames (`FrameWallClock`): the engine's delta read 130.9 ms over the 12 s hold.

The resupply's way out (M6 1 L3, `ResupplyPlanner.NeedsWayOut`) is the fallback since M6 4 W1: the composed walk goes first; when it fails and the home lifestone is within one landblock of the goal, the station walks out to the lifestone, then in again, its line naming the composed walk's failure.

## Doors on the routes (M5 item 5 d1, d2)

A closed door on a route is a stop, not a wall. `DoorCrossings` (`Movement/Wayfinding/DoorCrossings.cs`) reads the doors of the session's object table: a `NavDoor` has the guid, the position, the extent (the Setup's selection sphere radius times the scale: 0.89 m for the Aluvian house door, Setup 0x020019FF, not the 1 m fallback), Open (the Ethereal bit of its PhysicsState) and Locked (from its property update).

`DoorCrossings.Map` joins a door to the nearest sill within its extent: a tile lane, a room-graph exit, or a room-to-room portal that fits. An outdoor door with no sill that near is its own doorway when she can Use it ("A door in no doorway" below). `StepsOf` finds the first path segment that crosses the sill plane within the extent (`CrossArc`), and the runner stops at `CrossArc - DoorStandOffMetres` (1.3 m: the walker's radius plus 0.5 m, inside ACE's 2 m use radius).

`NavRunner` takes the doors through `INavDoorFeed` (`SessionDoorFeed`), which `JourneyRunLeg`, the fight walks and `WayfindScenario` set on every leg's runner. At a door it logs `purpose=door`, stops, sends the Use and waits, keys released, for the door's Ethereal state, then walks on. One more Use follows after `DoorRetrySeconds` (2 s; a door still animating ignores the first); no open within `DoorOpenSeconds` (5 s) ends the run Blocked `door-closed-timeout`. A door that closes again mid-crossing is Used once more, then the same failure. A door the server says is locked is blocked at the plan (`door-locked`), and a refused Use (the kill switch, a dry run) is `door-use-refused`. With a feed the verdict gains `door_steps= door_uses= doors_opened= doors_found_open=`. `INavDoorFeed.Version` is a number that moves when the set of doors changes; a feed that never changes its doors leaves it 0 (`SessionDoorFeed.Version`, F2).

Sight: an object goal whose sight line passes a closed door's doorway ends `ArrivedWithoutSight` ("closed door 0x.. stands between"). That closes the door half of `TODO(nav-sight-no-physics)`; the statics half stays open.

Locks: a CreateObject carries no lock (ACE `WorldObject_Networking.cs:845-892` @95ef426d), so Locked is known only from a property update, and a door never appraised reads as unlocked (`TODO(door-locked-unknown)`). ACE opens a locked door used from behind (`Door.cs:86-101`: the user in the door's back quadrant, `WorldObject.GetRelativeDir`), and the runner uses one its route meets from behind (`DoorCrossings.Behind`). A locked door is not routed round (`TODO(door-locked-replan)`).

Extents: `DoorCrossings.SetupExtents(dats)` is built once per host (headless and game) and returned as `IJourneyLegBody.SetupExtent`, closing `TODO(door-extent-host)` (d2); the fight walks and the death leg's walk take it too (F2).

Station line: the journey's `vendor` station and `VendorFactsRun` print `door_opened=yes|no` on the vendor line, after `vendor_frame_max_ms=`, report-only. It is yes only for a door the walk itself Used that then gained Ethereal while the watch was live (F2, 5-R2); a trip by place prints nothing.

The den's two doors (0x70105004 and 0x70105005, impregnable and locked) sit in no-go cell 0x104 and map to no doorway, and Tusker Temple has no door (d1). Tests: `DoorHostTests`, `DoorFeedTests`, `WayfindScenarioTests`, `WindowFramesStationTests`.

With the pilot at doors (`--pilot-doors`, on by default; "The ghost pilot", "The pilot at doors") the walk to a shut door is a plan that
ends at rest in the door's reach, and the stand-off above is the fall-back.

**A door crossed on plain land.** The doorway rules key on the route's doorway waypoints: the thin-doorway walk within `WalkNearDoorwayMetres` (3 m), and the last `PredictDoorHandOverMetres` (8 m) before a building's door left to the ordinary steering by the predictive steering and the ghost pilot. A door in a yard's wall can stand on a lattice leg with no such waypoint: villa 1423's gate 0x7CB6401F in 0xCB640124 lies 2.25 m past a 113 degree corner of the storage walk, on a 10.2 m leg from (48.5, 45.5) to (38.5, 43.5). A door step whose crossing has no doorway or indoor waypoint within 3 m along the route (`NavRunner.BareCrossing`) now counts as a doorway for those rules: she walks within 3 m of the crossing, the predictive steering hands over 8 m before it, and the pilot plans only to the vertex 8 m before it. When even the route's next vertex lies inside those 8 m of a door, the pilot leaves the route at once (`a door is within the doorway rules' stretch of the route's next vertex`), since a plan to that vertex hands her over at a run inside the stretch. Sprint 18 (22:08 UTC) found it: the gate stood open, so there was no stop to Use it; the pilot ran her to the corner, she turned in place at 9.5 m/s, coasted off the leg and stuck on the gate's jamb at (45.72, 46.24), and the replan from there found no path. The same walk with the gate shut arrived twice, because the stop and the server's walk-to-use put her in front of the gate. The walk is fixed for every run speed she can reach, since she walks there at the walk's fixed speed; `VillaPortalWalkDatTests` walks it at Run 158, 186 and ACE's cap of 800, the gate open and shut.

A door whose CreateObject says it cannot be used (Usable No) is never Used. Without the lever rule the run ends Blocked `door-lever` naming it, at the plan or at its stop (M6 4 w6a; Fort Tethana's gate door 0x72581042, opened only by its lever 0x72581044, TODO(door-lever)); with it, "Lever doors" below. ACE would open it on a Use (`Door.cs:86-101`), which retail's player cannot do.

### Lever doors (`--lever-doors`, on by default)

Some doors cannot be Used by a player: the Use text is "This door cannot be activated from here." and a lever, a button or another switch opens them.

**The table** (`Movement/Wayfinding/door-levers.json`, `DoorLevers`). Every placed Door (weenie type 19) whose ItemUseable is No and that is the parent of a `landblock_instance_link` to a placed Switch (weenie type 26): 966 doors and 1,418 links, every lever in its door's landblock. The file's `sources` hold the SELECTs. Each door has its guid, cell, origin and turn, its Setup, and its reset interval; each lever has the same and its use radius. Doors opened by a pressure plate, by another door or by a creature are left out.

**ACE's rule** (@95ef426d). `WorldObject.ActivateLinks` (`WorldObject_Links.cs`) has the parent door make itself the lever's activation target (`Door.SetLinkProperties`). A Use of the lever runs `Switch.OnActivate`: the lever's own animation, then `WorldObject.OnActivate`, which activates the door, and `Door.ActOnUse` opens it (`Door.Open` sets Ethereal at once). A Use of the lever while the door stands open shuts it, because the activator is the player and not the switch. `Door.Reset` shuts the door again its reset interval after the last use: 300 s for Fort Tethana's gate, between 6 s and 5,400 s over the table, and 30 s for a door whose weenie has none.

**The step** (`NavRunner.Levers.cs`). With the rule on, the door feed answers a door's levers (`INavDoorFeed.LeversOf`; `SessionDoorFeed` reads the table, and the lever's live place when the object table holds it). A route that crosses such a door while it is shut goes to the nearest lever first:

1. The goal becomes the lever, as an object goal within its use radius, and the walk plans again (`door-lever`).
2. At the lever she stands. Check: her body is within the use radius as the server measures it (`INavDoorFeed.LeverGap`). ACE's measure is `WorldObject.IsWithinUseRadiusOf` (`WorldObject_Use.cs`): `Position.CylinderDistance` between the two bodies, the length of the three-dimensional offset less both radii, with the height gap added when one body stands above the other's top. So a wall torch 1.5 m up counts its height. The feed measures from where her body stands, the place her client sends, which ACE measures from. It does not use the server's last echo of her (the session's `BodyDistance`), which trails a walk that has just stopped. Beyond the radius no Use is sent, since ACE would walk her towards the lever instead (`Player.HandleActionUseItem` and `CreateMoveToChain`, `Player_Move.cs`). In Magic combat mode `CreateMoveToChain` takes 0.2 m off the radius, so a Use that passes the check from within that last 0.2 m gets ACE's walk for the rest.
3. Act: the Use of the lever. Check: the door's Ethereal state.
4. The one recovery: a door still shut `DoorOpenSeconds` (5 s) after the Use gets one more Use. It waits the whole 5 s because a second Use that lands after the first has opened the door would shut it.
5. With the door open the goal is the run's own again, and the walk plans from the lever (`door-lever-open`) and goes through.

The door itself is never Used. Each way the step can fail ends the run Blocked by name:

| Name | When |
| --- | --- |
| `door-lever` | the feed knows no lever for the door: the rule is off, or the door is not in the table |
| `door-lever-unreachable` | no way leads to the lever, the way to it crosses the shut door itself, or where the way ends she is beyond the lever's use radius |
| `door-lever-no-open` | the door is still shut 5 s after the second Use |
| `door-lever-shut-again` | the door shut again before she was through it |

The verdict gains `lever_trips= lever_uses= lever_doors_opened=` when a trip was made.

**A door in no doorway.** `DoorCrossings.Map` joins a door to a building's doorway. An outdoor door with no doorway within its extent gets a crossing of its own, its place as the sill and its heading as the way through: always when she can Use it, and with the rule on when she cannot. These doors had no crossing before, and the walk met each as an obstacle with `door_steps=0`:

- Fort Tethana's gate 0x72581042 stands in a gap of the fort's wall that is no building's doorway (live 2026-12-01 19:50 UTC). She cannot Use it.
- The Pedestal Weak Spot (wcid 16919, a Door with ItemUseable Remote, unlocked, ResetInterval 60 s, UseRadius 2 m: `weenie_properties_*`) stands outdoors before the doorway of two foundries' entry buildings: Stonehold's 0x764D5029 before the doorway into 0x64D50131 (the Mammet Foundry Portal's), and Kara's 0x7BA17021 before the doorway into 0xBA170143 (the Colossus Foundry Portal's). Each is 1.40 m from its doorway's sill, measured as `Map` measures (the dats' doorway lane), beyond its extent of 1.149 m (Setup 0x02000D55's selection sphere). Its heading points out of the building, the way of the doorway's own outward: about 185 degrees at Stonehold and about 0 at Kara. Without its own crossing the run to the portal's front pressed on it and ended stuck: at Stonehold `goal-scarred` after 4 rungs (live 2026-12-03 13:27 UTC, leg `cell-10`), at Kara `goal-scarred` after 28 rungs (live 2026-12-03 22:37 UTC, leg `cell-12`, on a build without the rule). With it, the walk stops before the pedestal, Uses it, and walks through while it stands open (`PedestalDoorDatTests`, one row a pedestal: the planned route's door step, and the walk with the server's objects standing; `PlacedObjectsTests`).

**Fort Tethana's gate cannot be opened from outside.** Its lever 0x72581044 stands on the gatehouse, 4 m over the gate's ground (origin z 224.005 against 220.005, `landblock_instance`), and the stair up to it starts inside the walls. On the tiles of the fort's landblock and the two rings round it, a flood from outside the gate reaches nothing inside once the gate's gap is shut (`LeverDoorWalkDatTests.With_the_gate_shut_no_way_on_the_tiles_leads_into_fort_tethana`). So a walk from the Town Network's drop 0x2681001D ends `door-lever-unreachable` at its first plan: the way to the lever crosses the gate. A walk that starts inside does not open it either: the tile marks the gatehouse stair blocked, so the way to the lever ends on the ground under it, 3.96 m from the lever body to body against its use radius of 2.5 m, and the walk ends `door-lever-unreachable` with no Use sent (`TODO(door-lever-stair)`; `LeverDoorWalkDatTests.From_inside_the_fort_the_walk_comes_under_the_lever_and_stops_by_name_beyond_its_use_radius`).

**Offline.** The rig's doors are `OfflineDoors`. With `OfflineWalkRequest.Placed` they are the server's placed doors (docs/session.md section 217.4), and a door the table holds is worked by its levers. Without it, `OfflineWalkRequest.LeverDoors` places the table's doors of the landblocks round the start and the goal shut. The walk works them by the same rule: a Use of a lever within its use radius opens its door, and the door shuts again after its reset interval. The levers have no body there.

Tests: `NavRunnerTests.A_shut_door_that_cannot_be_used_is_opened_by_its_lever_or_the_walk_stops_by_name` (the rule, one row a case), `DoorLeversTests` (the table), `LeverDoorWalkDatTests` (a dungeon door both ways and the fort's gate, on the dats).

### Doors she holds the key of

Some doors are placed locked, and a quest hands out the key. A quest file names them with their keys (`locked_doors`, [session.md](session.md) section 58), and only
those are known: `QuestCatalog.LockedDoors(role)` holds the doors of the quests given to her role, by id. Every other locked door bars the way as before (`door-locked`).

**The plan** (`JourneyLegPlanner.ShutLockedDoors`, `LockedDoors.Shut`). Before a journey's walk in a landblock that holds such doors, each door whose key is not in her
packs and that does not stand open or unlocked in the object table shuts its passage in the room graph (`RoomGraph.Shut`). The plan then goes round it or finds no way. A
passage is shut one way: ACE opens a locked door for a user behind it (`Door.ActOnUse`, `DoorCrossings.Behind`), so a door that shuts behind her never keeps her in. A door
whose key she holds stays a way. The leg's log line counts the doors and the passages shut.

**The step** (`NavRunner.Keys.cs`). At a shut door the live object table says is locked against her (`DoorCrossings.LockedAgainst`), the walk stops as at any door and asks the door
feed for its key (`INavDoorFeed.KeyTo`; `SessionDoorFeed` answers with a key she holds of the class the quest's file names).

1. Check: the door is shut and locked. ACE takes a key's Use only on such a door (`UnlockerHelper.UseUnlocker`, Lock.cs @95ef426d).
2. Act: the key's Use on the door, from the door's stop.
3. Check: the door's Locked state, which the server sends. The door is then Used as any other.
4. The one recovery: a door still locked `DoorOpenSeconds` (5 s) after the key's Use gets the key once more. After that the run ends Blocked `door-key-no-unlock`.

A door that shut and locked again while she fought is read anew at its stop, and the key is Used again. A key takes three uses (`weenie_properties_int` type 92 of the nine keys),
and ACE deletes it with the last. The quest then fetches another ("Whom a quest is for", [session.md](session.md) section 58).

**Where the lock is read.** Two readers, for two questions. The plan asks whether a passage may be used, and there a door of a quest's file counts as locked until the object table says it
is not: the file says ACE places it so. The step asks whether to spend a use of the key, and there only the server's word counts: a property update, or the answer to the appraisal the walk
asks for when its route crosses the door. A door never spoken of is Used first, as any other.

**Offline.** `OfflineDoors` plays the key the walk is given (`OfflineWalkRequest.Keys`): its Use takes the lock off a shut, locked door and leaves it shut, and the door shuts and locks again after its reset interval. A key's uses are
not counted there.
Tests: `DoorLegTests`, `LostLightDoorsDatTests`, `LostLightWalkDatTests`.

## A portal off her level (`--hop-use-reach`, on by default)

Every walk's reach of a portal is measured in the plane: the seek's object goal within 2 m (`DenTravelStation.PortalRangeMetres`), the hop's own distances (`MetresBetween`) and the rig's arrival. ACE measures in height too.

**ACE's rule** (@95ef426d). A Use runs `Player.CreateMoveToChain` (`WorldObjects/Player_Move.cs`). It asks `Landblock.WithinUseRadius`, which is `WorldObject.IsWithinUseRadiusOf` (`WorldObjects/WorldObject_Use.cs`): `Position.CylinderDistance` (`Physics/Common/Position.cs`) against the target's UseRadius (PropertyFloat 54). The cylinder distance takes the length of the whole offset, height included, less the two radii. Out of reach, a portal is walked to by `Creature.MoveToPosition(target.Location)` at distance 0, the reach is asked again every 0.1 s, and the chain ends unsuccessful after 15 s (`defaultMoveToTimeout`). A portal also takes a body on touch (`PortalKeepOff`), which needs their spheres to meet.

**The case** (live, 2026-12-01T21:27:49Z to 21:28:22Z). The Crystal Mine Extreme portal 0x775D7007 (weenie 22868; UseRadius -0.1) stands at z 308.9 (`landblock_instance`), over open land at z 229.0. Six portals stand there over one another from z 285.4 to 429.6, and a body comes to them from the top: Access to Crystal Mines (weenie 22866, at z 235.3) puts it at 0x75D70015 (59.981, 108.173, 430.18). Dora ran to the land under the portal and stood 1.9 m from it in the plane and 79.8 m under it. Each of two Uses got a MoveToPosition to a point overhead; she ran under it, the stall rule ended that walk after 4.5 s and 3.0 s (`m6-moveto-no-progress`), and the hop failed `no-teleport`. The stall rule's cancel is not the cause: without it ACE's own chain ends the same way at 15 s.

**The rule** (`PortalUseReach`). A portal whose origin is more than a storey (3 m, `PortalKeepOff.StoreyMetres`) over or under her feet is off her level: at scale 1 its sphere reaches 2.78 m over its origin and a body stands 1.84 m tall, so nothing nearer the limit touches it either.

- **At the generation** an outdoor entry with no open node within the range and within a storey of its height is refused (`TODO(auto-ground-entry-off-the-land)`, docs/session.md 217.2). This is the fix for a generated ground.
- **In the hop** (`--hop-use-reach=off|report|on`, on by default: a bug fix whose cause is proved lands on, CLAUDE.md), after the seek and before the Use: `report` logs `hop-use-reach (report)` with both heights and sends the Use; `on` ends the hop `<key>:portal-off-her-level` in place of two Uses the server lets time out.

No way in is made through a portal to a drop in the air and down from there.

Tests: `PortalUseReachTests` (the rule and the option), `RungChangeTests.A_portal_off_her_level_after_the_seek_ends_the_hop_by_name_only_when_the_option_is_on`, `WayInLegDatTests.An_outdoor_entry_a_storey_or_more_over_its_open_land_is_refused_by_name` (on the dats). The offline rig has no server: it cannot show ACE's answer to a Use.

## Choosing the next hunt walk

The tour checks a timed return again after each interruption. A later slot must qualify for its own
return window. If the original monster has respawned, the tour ranks live targets and standing slots
again. While a return is pending, a visible target can fit on the way if both walks fit before the
scheduled respawn at the runner's measured speed. The estimate covers travel only. Combat triggers
another check. A wanted carrier still has priority.

A clear shot defers even a short optional corpse walk. A corpse already within hand reach costs no
walk. Short walks for wanted drops, a remembered cantrip or the last kill retain the usual safety
checks. Deferred corpses use the existing retry window. If an ordinary corpse disappears from view
outside the loot radius, it stays queued until the hunt brings her closer or the retry expires.
This avoids starting a walk that ends with an out-of-range refusal as soon as the corpse reappears.

## Trading on an outdoor platform

At Silencia's tower the roof is at 297.2 m and the outdoor map follows terrain at 282 m. From the
logged stop at (58.38, 111.11, 297.18) the vendor is just over four metres away. When both people
share an elevated outdoor cell, are within a step vertically and have a clear view within the short
Use distance, opening the shop lets the server walk the last steps. The normal facing and sight
checks and the confirmation that the shop opened still apply.

## Open TODOs

| TODO | What is open |
|---|---|
| `TODO(room-steps)` | a step inside a room (not at a doorway) is judged by the runner's physics only; doorways' sills are checked since M6 4 W4, stairs through level portals are walked since W6b, and since M6 14 (the guard task) a doorway whose sill stands over the room's floor is walked down static steps the physics follows from the sill (Shoichi's street door in Lin, 0xDA3B0109 over 0xDA3B0118: `CellRoutePlanner`'s steps down past a doorway). Renald's back room 0xA9B40141 is refused at the plan; the shop goal is 0xA9B4013F. Doors do not change it (d1): the den's two doors map to no doorway, and the room-to-room test uses a placeholder door |
| `TODO(wayfind-indoor-default)` | an indoor end of the `wayfind` scenario needs a position (`--to=<cell>@x,y,z`); the scenario does not guess a room's floor |
| `TODO(placement-cell-edge)` | a placement on a land cell's edge is refused (Collided) on flat ground; not traced to retail or the port |
| `TODO(nav-sight-no-physics)` | an object goal's sight is judged by the sweep only, not by physics. The door half is closed (d1): a closed door in the sight line is `ArrivedWithoutSight`; the statics half is open |
| `TODO(door-locked-unknown)` | a CreateObject carries no lock, so a door is read as unlocked until a property update says otherwise (ACE `WorldObject_Networking.cs:845-892`) |
| `TODO(door-locked-replan)` | a locked door no quest file names is blocked at the plan rather than routed round; the planner goes round those a quest file names ("Doors she holds the key of") |
| `TODO(hunt-crossing-stall)` | the hunt follower waits for a landblock crossing at most `HuntFollow.CrossingWaitSeconds` while the net pump runs, then builds it at once and logs this |
| `TODO(m4-harm-heal-resist)` | a drain-resistance enchantment above 1.0 scales a harm past its table range (the margin covers a small one) |
| `TODO(nav-static-footprint)` | some small statics collide about a metre past their stamp (0x02000246 in 0xA3B4, 0x020005C9 in 0xA6B4 on the forest route): the confirmer refuses a line at clearance 1 beside them; the straightening keeps clearance 2 and refusals Block only three in a row. A yaw-only physics part is still its oriented box (a tilted one is asked by its physics since M6 4 w5) |
| `TODO(m6-abode-pits)` | Tusker Abode and the Holding (one layout), M6 14 pits: the upper level's east half (166 floored cells) and west half (139) are joined by a running jump over the pit 0x2A9 (10 m brink to brink): the profiles' `jumps` section, the room graph's jump edge (`CellRoutePlanner.JumpsFrom`, taken only within the body's flight, `JumpReach`) and the runner's jump (`NavRunner.Jumps.cs`: line up, run with the bar filling, held at the brink by the edge slide, let go on a full bar; checked after: `jump-short`, `jump-fell`, `jump-bar`, `jump-reach`). Proven offline (`PitJumpDatTests`); open: the live jump (ACE's acceptance of the flight, the landing, the client's buffed run beside the server's) and the stub for any pit no profile names |
| `TODO(m6-abode-lower-level)` | the Abode's and the Holding's lower level (230 cells, the exit portal, 59 and 81 slots) is reached from the upper level only by a drop off the pit's brink onto the bridge 0x10C at z -12 (a walking jump, measured in M6 4 W6b; a running jump that falls short hits the far wall and ends on the pit floor at -18 beside the bridge, 15 cells joined to nothing), one way: hunting it needs a tour that drops in and leaves by the exit portal (which sets her down beside the entry) |
| `TODO(m6-abode-pit-fall)` | a jump that falls into the Abode's or the Holding's pit ends the run `jump-fell` on the pit floor (z -18, 0x...010F or 0x...0110: 15 cells joined to nothing) and the fight walk then fails by name; that the autopilot recalls (Lifestone Recall) and comes back to the ground is not proven offline |
| `TODO(m6-neydisa-network-front)` | from Neydisa's drop 0x95D60033 the outdoor plan finds no path to either front of the castle's Portal to Town Network (73.93, 74.99) in 0x95D6001C (not diagnosed: a wall or a building stamp); pinned by `TownNetworkWalkDatTests` |
| `TODO(m6-runner-sweep-rooms-frame)` | the runner's room sweeps after a plan (`NavRunner.SweepRooms`, the sight table between a route's room vertices) take 65 to 85 ms on the Facility Hub's 119-waypoint walks from the drop, in the frame of the runner's first plan (measured offline, `HubFirstPlanDatTests`); the plan itself takes 16 ms |
| `TODO(door-lever)` | a door opened only by a linked lever or switch (Usable No) stops the walk by name while the lever rule is off (`--lever-doors`, "Lever doors"), and always when the lever table does not hold it (a pressure plate's door) |
| `TODO(door-lever-stair)` | Fort Tethana's lever 0x72581044 stands on the gatehouse, and the tile marks the stair up to it blocked: no walk reaches it, from inside either |

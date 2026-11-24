using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Lifestone.Client.Movement;
using Lifestone.Data.Animation;
using Lifestone.Client.Diagnostics;
using Lifestone.Data.Physics;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.Transitions;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.World;
using Lifestone.Data.World.Cells;

namespace Lifestone.RetailOracle;

/// <summary>
/// Whole steps (docs/retail-oracle.md, "Whole steps"): the world walk's W7 moves (cache/world-walk/&lt;run&gt;/results.jsonl, from
/// src/Lifestone.WorldWalk/HardMoves.cs), each placed and stepped twice: by Lifestone (an <see cref="OfflineWalker"/> on a <see cref="PhysicsWorld"/>
/// of the 3 x 3 land blocks, retail switches) and by the client itself, in the world its own code built (World.cs): its own CPhysicsObj for the
/// human setup, placed with <c>CPhysicsObj::enter_world</c> and stepped with <c>CPhysicsObj::transition</c> and <c>SetPositionInternal</c>. The
/// placement, the start, the answer, the end and the ground flags are compared bit for bit.
/// </summary>
internal static unsafe partial class Program
{
    private static readonly (string Name, Func<RetailImage, Options, int> Run)[] StepVerbs =
    [
        ("steps", Steps),
    ];

    private const uint EnterWorld = 0x00516E10; // CPhysicsObj::enter_world(Position*)
    private const uint LeaveWorld = 0x005160A0; // CPhysicsObj::leave_world()

    /// <summary>
    /// Takes a body of the client's out of its world (<c>CPhysicsObj::leave_world</c>) once a verb is done with it, so a later verb's body
    /// meets only what Lifestone's side of that verb holds too.
    /// </summary>
    private static void LeaveClientWorld(RetailImage image, byte* body) => ((delegate* unmanaged[Thiscall]<byte*, void>)image.At(LeaveWorld))(body);
    private const uint TransitionTo = 0x005138C0; // CPhysicsObj::transition(Position *old, Position *new, int admin) -> CTransition*
    private const uint SetPositionFromTransition = 0x00515E30; // CPhysicsObj::SetPositionInternal(CTransition*)
    private const uint FrameCache = 0x00535B30; // Frame::cache: the matrix from the quaternion
    private const uint AddVisibleCell = 0x0052EAA0; // CEnvCell::add_visible_cell(cell_id) -> CEnvCell*
    private const uint GrabVisibleCellsOfCell = 0x0052EE80; // CEnvCell::grab_visible_cells: the cell's stab list into view
    private const uint FlushCells = 0x0052EB50; // CEnvCell::flush_cells: the static objects of every cell in view
    private const uint PositionVtable = 0x00797910;
    private const int ObjPosition = 0x48, ObjTransient = 0xAC; // CPhysicsObj: m_position (cell +4, frame +8, origin +0x3C), transient_state
    private const uint HumanSetup = OfflineWalker.HumanSetupId;

    private static int Steps(RetailImage image, Options o)
    {
        var tally = new Tally("steps");
        var walks = new Tally("walks");
        var repo = Path.GetDirectoryName(Path.GetDirectoryName(o.Client))!;
        var file = Path.Combine(repo, "cache", "world-walk", "sw2-moves", "results.jsonl");
        var dats = ClientWorld.Dats;
        var geometry = new PhysicsGeometryLibrary(dats);
        var builder = new LandblockCollisionBuilder(dats, geometry);
        var animations = new DatAnimationSource(dats);
        if (o.Trace != 0)
        {
            InstallStepTrace(image);
        }

        var blocks = 0;
        foreach (var line in File.ReadLines(file))
        {
            if (blocks++ >= o.Samples)
            {
                break;
            }

            using var doc = JsonDocument.Parse(line);
            var block = Convert.ToUInt32(doc.RootElement.GetProperty("id").GetString(), 16);
            if (o.Trace != 0 && block != o.Trace >> 16)
            {
                continue;
            }

            _traceBlock = block;

            var coord = new LandblockCoord((byte)(block >> 8), (byte)(block & 0xFF));

            // Lifestone, as HardMoves.Run builds it (with retail's switches).
            var world = new PhysicsWorld(PhysicsCompat.Retail);
            for (var dx = -1; dx <= 1; dx++)
            {
                for (var dy = -1; dy <= 1; dy++)
                {
                    if (coord.Offset(dx, dy) is { } near && LandDefs.IsOnMap(near))
                    {
                        world.Attach(builder.Build(near));
                    }
                }
            }

            var walker = OfflineWalker.Create(dats, world, NullLogSink.Instance, new OfflinePlayerWeenie(OfflinePlayerWeenie.PlaceholderRunSkill), geometry, animations);
            world.UseTime(0.0);

            // The client: its landscape around the block, and its own body.
            LoadLandscape(image, (block << 16) | 1, 1);
            _viewed = 0;
            Crash.Doing = $"CPhysicsObj::makeObject(0x{HumanSetup:X8}) for 0x{block:X4}";
            var body = (byte*)((delegate* unmanaged[Cdecl]<uint, uint, int, nint>)image.At(MakeObjectByData))(HumanSetup, 0x50000001, 1);
            if (body is null)
            {
                tally.Add(false, () => $"0x{block:X4}: the client made no body");
                continue;
            }

            var moveIndex = 0;
            foreach (var move in doc.RootElement.GetProperty("moves").EnumerateArray())
            {
                // A random heading is the move's own (seed, block, move), so a traced move faces the way it faced in the full run.
                var headings = new Random(unchecked((o.Seed * 7919) + ((int)block * 104729) + moveIndex++));
                var kind = move.GetProperty("kind").GetString();
                var cell = move.GetProperty("cell").GetUInt32();
                var at = new Vector3(move.GetProperty("x").GetSingle(), move.GetProperty("y").GetSingle(), move.GetProperty("z").GetSingle());
                var way = new Vector2(move.GetProperty("dx").GetSingle(), move.GetProperty("dy").GetSingle());
                var step = new Vector3(way * o.Stride, 0f);
                var q = o.Heading switch
                {
                    "way" => Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.Atan2(-way.X, way.Y)),
                    "random" => Quaternion.CreateFromAxisAngle(Vector3.UnitZ, (float)(headings.NextDouble() * Math.PI * 2.0)),
                    _ => Quaternion.Identity,
                };

                // Lifestone.
                var tracing = o.Trace != 0 && cell == o.Trace;
                if (tracing)
                {
                    Console.WriteLine($"trace 0x{block:X4} {kind} at 0x{cell:X8} {V(at)} way {way.X:R},{way.Y:R}: ours");
                    TransitionTrace.Sink = Console.WriteLine;
                }

                var oursPlaced = walker.Place(new CellFrame(cell, new AcFrame(at, q)));
                var oursStart = walker.Position;
                var (oursOk, oursEnd, oursGround) = oursPlaced ? OursStep(walker, step) : (false, oursStart, walker.OnGround);
                TransitionTrace.Sink = null;

                // The client. An environment cell is in view, as the client puts the viewer's cell and its stab list there: CEnvCell::add_visible_cell
                // (0x0052EAA0, as CEnvCell::grab_visible 0x0052ECA0 does, the land block at +0xF0) and CEnvCell::grab_visible_cells (0x0052EE80).
                if (o.ViewAll && (cell & 0xFFFF) >= 0x100)
                {
                    // --view=all: every env cell of the block in view, not only the start cell's stab list.
                    foreach (var id in CellDiscovery.EnumerateEnvCellIds(dats, coord))
                    {
                        var c = (byte*)((delegate* unmanaged[Cdecl]<uint, nint>)image.At(AddVisibleCell))(id);
                        if (c is not null)
                        {
                            *(nint*)(c + 0xF0) = ((delegate* unmanaged[Thiscall]<byte*, uint, nint>)image.At(GetLandblock))(_landscape, (block << 16) | 1);
                        }
                    }
                }

                ViewFrom(image, block, cell);

                if (tracing)
                {
                    Console.WriteLine($"trace 0x{block:X4} {kind} at 0x{cell:X8} {V(at)} way {way.X:R},{way.Y:R}: the client");
                }

                Hooks.Enabled = tracing;
                Crash.Doing = $"the client's enter_world for 0x{block:X4} {kind} at 0x{cell:X8} {V(at)}";
                var p = NewPosition(image, cell, at, q);
                var theirsPlaced = ((delegate* unmanaged[Thiscall]<byte*, byte*, int>)image.At(EnterWorld))(body, p) != 0;
                NativeMemory.Free(p);
                var theirsStartCell = *(uint*)(body + ObjPosition + 4);
                var theirsStart = *(Vector3*)(body + ObjPosition + 8 + 0x34);
                Hooks.Enabled = false;
                ViewFrom(image, block, theirsStartCell);
                Hooks.Enabled = tracing;
                var theirsOk = false;
                var theirsWhy = "no transition";
                if (theirsPlaced)
                {
                    Crash.Doing = $"the client's transition for 0x{block:X4} {kind} at 0x{cell:X8} {V(at)}";
                    (theirsOk, theirsWhy) = TheirsStep(image, body, step);
                }

                Hooks.Enabled = false;
                var theirsEndCell = *(uint*)(body + ObjPosition + 4);
                var theirsEnd = *(Vector3*)(body + ObjPosition + 8 + 0x34);
                var transient = *(uint*)(body + ObjTransient);
                var theirsGround = (transient & 3) == 3;

                var differences = new List<string>();
                if (theirsPlaced != oursPlaced)
                {
                    differences.Add($"placed retail {theirsPlaced} ours {oursPlaced}");
                }
                else if (oursPlaced)
                {
                    if (theirsStartCell != oursStart.CellId || !SameV(theirsStart, oursStart.Origin))
                    {
                        differences.Add($"start retail 0x{theirsStartCell:X8} {V(theirsStart)} ours 0x{oursStart.CellId:X8} {V(oursStart.Origin)}");
                    }

                    if (theirsOk != oursOk)
                    {
                        differences.Add($"ok retail {theirsOk} ours {oursOk}");
                    }

                    if (theirsEndCell != oursEnd.CellId || !SameV(theirsEnd, oursEnd.Origin))
                    {
                        differences.Add($"end retail 0x{theirsEndCell:X8} {V(theirsEnd)} ours 0x{oursEnd.CellId:X8} {V(oursEnd.Origin)}");
                    }

                    if (theirsGround != oursGround)
                    {
                        differences.Add($"ground retail {theirsGround} (0x{transient:X}) ours {oursGround}");
                    }
                }

                var obstacle = walker.Physics.LastTransitionObstacle;
                var oursWhy = $"{obstacle.Kind} normal {V(obstacle.Normal)} object 0x{obstacle.Object?.Id ?? 0:X8} refused {obstacle.StepRefused}";
                tally.Add(differences.Count == 0, () => $"0x{block:X4} {kind} at 0x{cell:X8} {V(at)} way {way.X:R},{way.Y:R}: {string.Join("; ", differences)} | retail: {theirsWhy} | ours: {oursWhy}");

                // --walk=N: N more strides on from where each side stands, the contact state carried, compared after each; a walk stops at its first
                // difference.
                for (var k = 1; k <= o.Walk && differences.Count == 0 && oursPlaced && theirsPlaced; k++)
                {
                    Crash.Doing = $"the walk from 0x{block:X4} {kind} at 0x{cell:X8} {V(at)}, stride {k}";
                    if (tracing)
                    {
                        Console.WriteLine($"trace 0x{block:X4} {kind} at 0x{cell:X8} {V(at)} way {way.X:R},{way.Y:R} stride {k}: ours");
                        TransitionTrace.Sink = Console.WriteLine;
                    }

                    (oursOk, oursEnd, oursGround) = OursStep(walker, step);
                    TransitionTrace.Sink = null;
                    if (tracing)
                    {
                        Console.WriteLine($"trace 0x{block:X4} {kind} at 0x{cell:X8} {V(at)} way {way.X:R},{way.Y:R} stride {k}: the client");
                    }

                    ViewFrom(image, block, *(uint*)(body + ObjPosition + 4));
                    Hooks.Enabled = tracing;
                    (theirsOk, theirsWhy) = TheirsStep(image, body, step);
                    Hooks.Enabled = false;
                    theirsEndCell = *(uint*)(body + ObjPosition + 4);
                    theirsEnd = *(Vector3*)(body + ObjPosition + 8 + 0x34);
                    transient = *(uint*)(body + ObjTransient);
                    theirsGround = (transient & 3) == 3;
                    if (theirsOk != oursOk)
                    {
                        differences.Add($"ok retail {theirsOk} ours {oursOk}");
                    }

                    if (theirsEndCell != oursEnd.CellId || !SameV(theirsEnd, oursEnd.Origin))
                    {
                        differences.Add($"end retail 0x{theirsEndCell:X8} {V(theirsEnd)} ours 0x{oursEnd.CellId:X8} {V(oursEnd.Origin)}");
                    }

                    if (theirsGround != oursGround)
                    {
                        differences.Add($"ground retail {theirsGround} (0x{transient:X}) ours {oursGround}");
                    }

                    var stride = k;
                    walks.Add(differences.Count == 0, () => $"0x{block:X4} {kind} at 0x{cell:X8} {V(at)} way {way.X:R},{way.Y:R} stride {stride}: {string.Join("; ", differences)} | retail: {theirsWhy}");
                }
            }

            LeaveClientWorld(image, body);
        }

        var result = tally.Report();
        return o.Walk > 0 ? walks.Report() | result : result;
    }

    private static uint _viewed;

    /// <summary>
    /// What CellManager::ChangePosition (0x00455AD0) does when the viewer's cell changes, before the next frame's transition: outdoors,
    /// LScape::grab_visible_cells (0x00505920: each block's buildings, their cells and objects); in an environment cell, CEnvCell::add_visible_cell
    /// (0x0052EAA0, the land block at +0xF0 as CEnvCell::grab_visible 0x0052ECA0 sets it) and CEnvCell::grab_visible_cells (0x0052EE80, its stab
    /// list); then CEnvCell::flush_cells (0x0052EB50), which gives each cell in view its static objects (vtable slot 39,
    /// CEnvCell::init_static_objects 0x0052CF60), CObjCell::init_objects (0x0052C030) and CObjCell::add_static_to_global_lights (0x0052BF60, patched
    /// to nothing). A dungeon cell that sees no outside also has ChangePosition release the landscape (LScape::release_all); the oracle keeps it,
    /// which a transition from such a cell cannot reach.
    /// </summary>
    private static void ViewFrom(RetailImage image, uint block, uint cell)
    {
        if (cell == _viewed)
        {
            return;
        }

        _viewed = cell;
        Crash.Doing = $"bringing the view to 0x{cell:X8}";
        if ((cell & 0xFFFF) >= 0x100)
        {
            var envCell = (byte*)((delegate* unmanaged[Cdecl]<uint, nint>)image.At(AddVisibleCell))(cell);
            if (envCell is not null)
            {
                *(nint*)(envCell + 0xF0) = ((delegate* unmanaged[Thiscall]<byte*, uint, nint>)image.At(GetLandblock))(_landscape, (block << 16) | 1);
                ((delegate* unmanaged[Thiscall]<byte*, void>)image.At(GrabVisibleCellsOfCell))(envCell);
            }
        }
        else
        {
            ((delegate* unmanaged[Thiscall]<byte*, void>)image.At(GrabVisibleCells))(_landscape);
        }

        ((delegate* unmanaged[Cdecl]<void>)image.At(FlushCells))();
    }

    /// <summary>One stride of Lifestone's walker: <c>CPhysicsObj::transition</c> and <c>SetPositionInternal</c> to its position plus <paramref name="step"/>.</summary>
    private static (bool Ok, CellFrame End, bool Ground) OursStep(OfflineWalker walker, Vector3 step)
    {
        var start = walker.Position;
        var ok = walker.Physics.TryTransitionTo(new CellFrame(start.CellId, new AcFrame(start.Origin + step, start.Frame.Orientation)));
        return (ok, walker.Position, walker.OnGround);
    }

    /// <summary>
    /// One stride of the client's body: <c>CPhysicsObj::transition</c> from its position to its position plus <paramref name="step"/> (its own
    /// orientation), then <c>SetPositionInternal</c>; with what the transition met (its COLLISIONINFO at +0x270), read before the position is taken.
    /// </summary>
    private static (bool Ok, string Why) TheirsStep(RetailImage image, byte* body, Vector3 step)
    {
        var cell = *(uint*)(body + ObjPosition + 4);
        var frame = body + ObjPosition + 8;
        var q = new Quaternion(*(float*)(frame + 4), *(float*)(frame + 8), *(float*)(frame + 12), *(float*)frame);
        var origin = *(Vector3*)(frame + 0x34);
        var from = NewPosition(image, cell, origin, q);
        var to = NewPosition(image, cell, origin + step, q);
        var why = "no transition";
        var ok = false;
        var transit = ((delegate* unmanaged[Thiscall]<byte*, byte*, byte*, int, nint>)image.At(TransitionTo))(body, from, to, 0);
        if (transit != 0)
        {
            var ci = (byte*)transit + 0x270;
            var met = *(byte**)(ci + 0x78);
            var setup = met is null ? 0u : ((delegate* unmanaged[Thiscall]<byte*, uint>)image.At(0x0050F430))(met);
            why = $"collision {(*(int*)(ci + 0x48) != 0 ? V(*(Vector3*)(ci + 0x4C)) : "none")} sliding {(*(int*)(ci + 0x38) != 0 ? V(*(Vector3*)(ci + 0x3C)) : "none")} environment {*(int*)(ci + 0x7C)} contact {(*(int*)(ci + 0x18) != 0 ? P(*(Plane*)(ci + 0x1C)) : "none")} object setup 0x{setup:X8}";

            // As CPhysicsObj::UpdateObjectInternal does: transition() already lowered the transition level (CTransition::cleanupTransition) before it
            // returned; the transition stays valid until the next one, and the caller only takes its position.
            ((delegate* unmanaged[Thiscall]<byte*, nint, void>)image.At(SetPositionFromTransition))(body, transit);
            ok = true;
        }

        NativeMemory.Free(from);
        NativeMemory.Free(to);
        return (ok, why);
    }

    /// <summary>
    /// The step trace (<c>--trace=&lt;cell&gt;</c>): entry hooks on the client's transition functions (11.6096), each printing what it was handed. CTransition:
    /// SPHEREPATH at +0x20 (check_cell +0x128, check_pos +0x12C: cell +0x130, origin +0x168; global_sphere pointer +0x34), COLLISIONINFO at +0x270.
    /// </summary>
    private static void InstallStepTrace(RetailImage image)
    {
        static string Check(uint t) => $"check 0x{*(uint*)(t + 0x130):X8} {V(*(Vector3*)(t + 0x168))} sphere {V(**(Vector3**)(t + 0x34))}";
        static string Normals(uint t)
        {
            var ci = (byte*)t + 0x270;
            return $"collision {(*(int*)(ci + 0x48) != 0 ? V(*(Vector3*)(ci + 0x4C)) : "none")} sliding {(*(int*)(ci + 0x38) != 0 ? V(*(Vector3*)(ci + 0x3C)) : "none")} contact {(*(int*)(ci + 0x18) != 0 ? P(*(Plane*)(ci + 0x1C)) : "none")}";
        }

        static string CellId(uint cell)
        {
            for (var at = 0u; at < 0x100; at += 4)
            {
                var v = *(uint*)(cell + at);
                if ((v & 0xFFFF) is >= 0x100 and < 0xFFFE && v >> 16 != 0 && v >> 24 < 0xFF && (v & 0xFFFF0000) == (_traceBlock << 16))
                {
                    return $"0x{v:X8}";
                }
            }

            return $"cell@0x{cell:X8}";
        }

        Hooks.Install(image, 0x0050C8C0, 6, r => Console.WriteLine($"  find_transitional_position {Check(r.Ecx)}"));
        Hooks.Install(image, 0x0050CC40, 5, r => Console.WriteLine($"  find_placement_position {Check(r.Ecx)}"));
        Hooks.Install(image, 0x0050C520, 6, r => Console.WriteLine($"  find_placement_pos {Check(r.Ecx)}"));
        Hooks.Install(image, 0x0050C1C0, 5, r => Console.WriteLine($"  transitional_insert({r.Arg(0)}) {Check(r.Ecx)} {Normals(r.Ecx)}"));
        Hooks.Install(image, 0x0050B540, 7, r => Console.WriteLine($"  validate_transition(state {r.Arg(0)}) {Check(r.Ecx)} {Normals(r.Ecx)}"));
        Hooks.Install(image, 0x0050C0E0, 5, r => Console.WriteLine($"  step_up(normal {V(*(Vector3*)r.Arg(0))}) {Check(r.Ecx)}"));
        Hooks.Install(image, 0x0050BD70, 7, r => Console.WriteLine($"  step_down({BitConverter.UInt32BitsToSingle(r.Arg(0)):R}, {BitConverter.UInt32BitsToSingle(r.Arg(1)):R}) {Check(r.Ecx)}"));
        Hooks.Install(image, 0x0050BEA0, 5, r => Console.WriteLine($"  edge_slide {Check(r.Ecx)}"));
        Hooks.Install(image, 0x0050B1A0, 7, r => Console.WriteLine($"  cliff_slide(plane {P(*(Plane*)r.Arg(0))}) {Check(r.Ecx)}"));
        Hooks.Install(image, 0x0050AAD0, 11, r => Console.WriteLine($"  set_collision_normal {V(*(Vector3*)r.Arg(0))} from 0x{Linked(image, r.ReturnAddress):X8}"));
        Hooks.Install(image, 0x0050AB30, 5, r => Console.WriteLine($"  set_sliding_normal {V(*(Vector3*)r.Arg(0))} from 0x{Linked(image, r.ReturnAddress):X8}"));
        Hooks.Install(image, 0x0050A940, 8, r => Console.WriteLine($"  insert_into_cell({(r.Arg(0) == 0 ? "null" : CellId(r.Arg(0)))}, {r.Arg(1)})"));
        Hooks.Install(image, 0x0050B920, 5, r => Console.WriteLine($"  check_other_cells({(r.Arg(0) == 0 ? "null" : CellId(r.Arg(0)))})"));
        Hooks.Install(image, 0x0053B1A0, 7, r =>
        {
            var t = r.Arg(0);
            var sphere = *(byte**)(t + 0x44);
            Console.WriteLine($"  BSPTREE::find_collisions local {V(*(Vector3*)sphere)} r {*(float*)(sphere + 12):R} curr {V(**(Vector3**)(t + 0x54))} scale {BitConverter.UInt32BitsToSingle(r.Arg(1)):R}");
        });
        Hooks.Install(image, 0x0050BAC0, 6, r => Console.WriteLine($"  check_walkable({BitConverter.UInt32BitsToSingle(r.Arg(0)):R}) {Check(r.Ecx)}"));
        Hooks.Install(image, 0x0053A950, 6, _ => Console.WriteLine("  BSPTREE::adjust_to_plane"));
        Hooks.Install(image, 0x0053ADF0, 7, _ => Console.WriteLine("  BSPTREE::collide_with_pt"));
        Hooks.Install(image, 0x0053ABB0, 7, _ => Console.WriteLine("  BSPTREE::slide_sphere"));
        Hooks.Install(image, 0x0053AF70, 5, _ => Console.WriteLine("  BSPTREE::step_sphere_down"));
        Hooks.Install(image, 0x0053A6C0, 5, _ => Console.WriteLine("  BSPTREE::placement_insert"));
        Hooks.Install(image, 0x005385E0, 9, _ => Console.WriteLine("  SPHEREPATH::set_collide"));
        Hooks.Install(image, 0x0053AD20, 7, _ => Console.WriteLine("  SPHEREPATH::set_walkable"));
        Hooks.Install(image, 0x0050CE80, 6, _ => Console.WriteLine("  SPHEREPATH::step_up_slide"));
        Hooks.Install(image, 0x0050D750, 6, _ => Console.WriteLine("  SPHEREPATH::precipice_slide"));
        Hooks.Install(image, 0x00537C80, 7, _ => Console.WriteLine("  CSphere::slide_sphere(displacement)"));
        Hooks.Install(image, 0x00538180, 8, _ => Console.WriteLine("  CSphere::slide_sphere(normal)"));
        Hooks.Install(image, 0x00538750, 7, _ => Console.WriteLine("  CSphere::slide_sphere(check)"));
        Hooks.Install(image, 0x00537F70, 8, _ => Console.WriteLine("  CSphere::collide_with_point"));
        Hooks.Install(image, 0x00537A60, 5, _ => Console.WriteLine("  CSphere::step_sphere_down"));
        Hooks.Install(image, 0x005386E0, 8, _ => Console.WriteLine("  CSphere::land_on_sphere"));
        Hooks.Install(image, 0x00538F50, 7, _ => Console.WriteLine("  CPolygon::adjust_sphere_to_plane"));
        Hooks.Install(image, 0x0052CD40, 6, r => Console.WriteLine($"  CEnvCell::find_env_collisions {CellId(r.Ecx)}"));
    }

    private static uint _traceBlock;

    /// <summary>The linked address (as the disassembly shows it) of an address in the mapped image.</summary>
    private static uint Linked(RetailImage image, uint mapped) => mapped - (uint)image.At(0x00400000) + 0x00400000;

    /// <summary>A client <c>Position</c> (0x48 bytes): its vtable, the cell, and a frame of <paramref name="q"/> at <paramref name="origin"/> (its matrix cached).</summary>
    private static byte* NewPosition(RetailImage image, uint cell, Vector3 origin, Quaternion q)
    {
        var p = (byte*)NativeMemory.AllocZeroed(0x48);
        *(nint*)p = image.At(PositionVtable);
        *(uint*)(p + 4) = cell;
        var frame = p + 8;
        *(float*)frame = q.W;
        *(float*)(frame + 4) = q.X;
        *(float*)(frame + 8) = q.Y;
        *(float*)(frame + 12) = q.Z;
        *(Vector3*)(frame + 0x34) = origin;
        ((delegate* unmanaged[Thiscall]<byte*, void>)image.At(FrameCache))(frame);
        return p;
    }
}

using System.Numerics;
using System.Runtime.InteropServices;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement;
using Lifestone.Client.Movement.Routes;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session;
using Lifestone.Data.Animation;
using Lifestone.Data.Dat;
using Lifestone.Data.Motion;
using Lifestone.Data.Physics;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.Transitions;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.World;
using Lifestone.Data.World.Cells;

namespace Lifestone.RetailOracle;

/// <summary>
/// Lockstep on walked legs (docs/retail-oracle.md, "Lockstep"): Lifestone's route walker drives its player through the controller, and every call
/// the controller makes into the body (<see cref="PlayerMovementController.BodyCommands"/>) is handed to the client's own body at the same point of
/// the frame. Each body then moves itself: its own motion interpreter, its own physics, its own collision. The legs are the walk bench's: its 40 hub
/// legs (`lockstep-hubs`) and the world walk's room legs on the bench's 77 landblocks (`lockstep-rooms`).
/// </summary>
internal static unsafe partial class Program
{
    /// <summary>WalkBenchDatTests' hubs: the Town Network's and the Facility Hub's arrival cells and the rooms its legs reach.</summary>
    private static readonly (LandblockCoord Hub, ushort Arrival, ushort[] Rooms)[] BenchHubs =
    [
        (new LandblockCoord(0x00, 0x07), 0x0143, [0x0124, 0x0126, 0x012A, 0x012D, 0x013D, 0x0150, 0x015F, 0x0160, 0x016C, 0x0176, 0x0117]),
        (new LandblockCoord(0x8A, 0x02), 0x0212, [0x0118, 0x0119, 0x011A, 0x011E, 0x011F, 0x0121, 0x0122, 0x0123, 0x01F4]),
    ];

    /// <summary>tools/walk-bench.ps1's rooms landblocks: the first 60 with rooms, the dungeon grounds and both hubs.</summary>
    private static readonly ushort[] BenchRoomBlocks =
    [
        .. Enumerable.Range(1, 0x3C).Select(i => (ushort)i),
        0x0103, 0x0105, 0x0162, 0x019A, 0x5748, 0x5749, 0x5948, 0x5A48, 0x5B46, 0x5B47, 0x5B48, 0x5B4A, 0x5C43, 0x5C45, 0x5C4A, 0x5D43, 0x8A02,
    ];

    private const uint StopCompletelyOfObject = 0x00510C50; // CPhysicsObj::StopCompletely(int send_event) -> uint
    private const uint CancelMoveToOfObject = 0x00510CC0; // CPhysicsObj::cancel_moveto()
    private const uint StopInterpolatingOfObject = 0x0050F610; // CPhysicsObj::StopInterpolating()
    private const double LegFps = 60.0;

    /// <summary>
    /// The 40 hub legs of the walk bench (from each hub's arrival to every room and back, from the room's frame), each until the route walker is done
    /// or 120 s at 60 frames a second, with the live runner's options (predictive steering, outdoors too). `--sample=n` runs leg n alone.
    /// </summary>
    private static int LockstepHubs(RetailImage image, Options o)
    {
        if (o.Trace != 0)
        {
            InstallStepTrace(image);
        }

        var tally = new Tally("lockstep-hubs");
        var kit = new LegKit();
        var leg = 0;
        foreach (var (hub, arrival, rooms) in BenchHubs)
        {
            var block = ((uint)hub.X << 8) | hub.Y;
            var lb = block << 16;
            var collision = new LandblockCollisionBuilder(kit.Dats, kit.Geometry, kit.Structures).Build(hub);
            var graph = new RoomGraph(LandblockCellSet.Load(kit.Structures, hub), RoomGraph.BuildingDoorwayLean);
            LoadLandscape(image, lb | 1, 1);
            _viewed = 0;
            _traceBlock = block;
            foreach (var room in rooms)
            {
                foreach (var (fromLow, toLow) in new[] { (arrival, room), (room, arrival) })
                {
                    leg++;
                    if (o.Sample != 0 && leg != o.Sample)
                    {
                        continue;
                    }

                    var world = new PhysicsWorld(PhysicsCompat.Retail);
                    world.Attach(collision);
                    using var pair = new LegPair(image, tally, kit, world, block, 0x50000100u + (uint)leg);
                    var from = lb | fromLow;
                    var to = lb | toLow;
                    var name = $"leg {leg} 0x{from:X8}-0x{toLow:X4}";
                    var start = new CellFrame(from, new AcFrame(graph.RoomFrame(from)!.Value.Origin + new Vector3(0f, 0f, 0.05f), Quaternion.Identity));
                    if (!pair.Place(start, name))
                    {
                        continue;
                    }

                    using var check = new RouteConfirmer(world, pair.Walker.Physics.Setup!);
                    var options = new NavRunnerOptions { Name = "oracle", ScarClock = pair.Time, PredictiveSteering = true, PredictiveOutdoors = true };
                    pair.Walk(new RoomPathSource(graph), check, options, NavGoal.ToPoint(new NavPoint(lb, graph.RoomFrame(to)!.Value.Origin), to), 120.0, name, o);
                }
            }
        }

        return tally.Report();
    }

    /// <summary>
    /// The world walk's room legs (Lifestone.WorldWalk's rooms verb, RoomWalks.WalkLegs) on the bench's landblocks (`--samples` of them): every pair of
    /// rooms a passable doorway joins, and every two buildings' doors that face each other, from where the room stands her (RoomStanding.Stand), with
    /// the ordinary steering, each until done or 30 s plus a second a metre. One walker and one client body walk a landblock's legs in turn, each leg
    /// placed fresh on both; a leg that parts the two ends its landblock. `--sample=n` runs leg n alone.
    /// </summary>
    private static int LockstepRooms(RetailImage image, Options o)
    {
        if (o.Trace != 0)
        {
            InstallStepTrace(image);
        }

        var tally = new Tally("lockstep-rooms");
        var kit = new LegKit();
        var builder = new LandblockCollisionBuilder(kit.Dats, kit.Geometry, kit.Structures);
        var leg = 0;
        var blocks = 0;
        foreach (var id in BenchRoomBlocks)
        {
            if (blocks++ >= o.Samples)
            {
                break;
            }

            var coord = new LandblockCoord((byte)(id >> 8), (byte)(id & 0xFF));
            var cells = LandblockCellSet.Load(kit.Structures, coord);
            if (cells.Count == 0)
            {
                continue;
            }

            var graph = new RoomGraph(cells, RoomGraph.BuildingDoorwayLean);
            var rooms = new Dictionary<uint, CellFrame>();
            foreach (var cellId in cells.Ids)
            {
                if (graph.RoomFrame(cellId) is { } frame)
                {
                    rooms[cellId] = frame;
                }
            }

            var pairs = PassablePairs(cells, graph, rooms);
            var block = (uint)id;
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

            LoadLandscape(image, (block << 16) | 1, 1);
            _viewed = 0;
            _traceBlock = block;
            using var pair = new LegPair(image, tally, kit, world, block, 0x50000100u + block);
            var standing = new Dictionary<uint, CellFrame>();
            foreach (var (cellId, frame) in rooms)
            {
                if (RoomStanding.Stand(pair.Walker, world, graph, rooms, frame, out _, out _, out _) is { } spot)
                {
                    standing[cellId] = spot.Frame;
                }
            }

            using var check = new RouteConfirmer(world, pair.Walker.Physics.Setup!);
            var source = new RoomPathSource(graph);
            var walked = 0;
            var parted = false;
            foreach (var (from, to) in pairs)
            {
                if (!standing.TryGetValue(from, out var start) || !standing.TryGetValue(to, out var goal))
                {
                    continue;
                }

                leg++;
                if (o.Sample != 0 && leg != o.Sample)
                {
                    continue;
                }

                var name = $"leg {leg} 0x{from:X8}-0x{to & 0xFFFF:X4}";
                if (!pair.Place(start, name))
                {
                    parted = true;
                    break;
                }

                walked++;
                var options = new NavRunnerOptions { Name = "oracle", ScarClock = pair.Time };
                var seconds = 30.0 + Vector3.Distance(start.Origin, goal.Origin);
                if (!pair.Walk(source, check, options, NavGoal.ToPoint(new NavPoint(to & 0xFFFF0000u, goal.Origin), to), seconds, name, o, quiet: true))
                {
                    parted = true;
                    break;
                }
            }

            Console.WriteLine($"0x{block:X4}: {walked} of {pairs.Count} legs walked{(parted ? ", parted" : string.Empty)}");
        }

        return tally.Report();
    }

    /// <summary>
    /// The room pairs Lifestone.WorldWalk's RoomWalks.Survey walks: each portal between two rooms of the landblock that the graph leaves open, once
    /// each way it is listed, then each two buildings' doors that face each other (<see cref="RoomGraph.PairedDoors"/>).
    /// </summary>
    private static List<(uint From, uint To)> PassablePairs(LandblockCellSet cells, RoomGraph graph, Dictionary<uint, CellFrame> rooms)
    {
        var pairs = new List<(uint From, uint To)>();
        var seen = new HashSet<(uint, uint)>();
        foreach (var cellId in cells.Ids)
        {
            var cell = cells.GetCell(cellId)!;
            foreach (var portal in cell.Portals)
            {
                if (portal.LeadsOutside || cells.GetCell(portal.OtherCellId) is null || graph.ClosedCause(cell, portal) is not null)
                {
                    continue;
                }

                if (rooms.ContainsKey(cellId) && rooms.ContainsKey(portal.OtherCellId) && seen.Add((cellId, portal.OtherCellId)))
                {
                    pairs.Add((cellId, portal.OtherCellId));
                }
            }
        }

        foreach (var (from, to) in graph.PairedDoors)
        {
            if (rooms.ContainsKey(from.CellId) && rooms.ContainsKey(to.CellId) && seen.Add((from.CellId, to.CellId)))
            {
                pairs.Add((from.CellId, to.CellId));
            }
        }

        return pairs;
    }

    /// <summary>What every leg shares: the dats' libraries, the walker's weenie and the client's stub of it (one a run: its code stubs take address space).</summary>
    private sealed class LegKit
    {
        public LegKit()
        {
            Dats = ClientWorld.Dats;
            Geometry = new PhysicsGeometryLibrary(Dats);
            Structures = new CellStructureLibrary(Dats);
            Animations = new DatAnimationSource(Dats);
            Weenie = new OfflinePlayerWeenie(OfflinePlayerWeenie.PlaceholderRunSkill);
            Assert(Weenie.TryGetRunRate(out var runRate), "the walker's weenie has a run rate");
            StubWeenie = (nint)Program.StubWeenie(Weenie, runRate);
        }

        public DatSet Dats { get; }

        public PhysicsGeometryLibrary Geometry { get; }

        public CellStructureLibrary Structures { get; }

        public DatAnimationSource Animations { get; }

        public OfflinePlayerWeenie Weenie { get; }

        public nint StubWeenie { get; }
    }

    /// <summary>
    /// Lifestone's walker with its offline session, and the client's body with the same id, for a run of legs: the controller's calls reach the
    /// client's body at the same point of each frame (one before Lifestone's physics step at once, one after it once the client's step has run).
    /// </summary>
    private sealed class LegPair : IDisposable
    {
        private readonly RetailImage _image;
        private readonly Tally _tally;
        private readonly byte* _body;
        private readonly uint _block;
        private readonly List<BodyCommand> _waiting = [];
        private readonly MovementAudit _audit;
        private double _stepBefore;
        private bool _clientStepped;
        private bool _clientInWorld;
        private string _name = string.Empty;

        public LegPair(RetailImage image, Tally tally, LegKit kit, PhysicsWorld world, uint block, uint bodyId)
        {
            _image = image;
            _tally = tally;
            _block = block;
            Time = new SimulatedTime();
            Session = GameSession.Offline(_ => { }, Time, NullLogSink.Instance);
            _audit = new MovementAudit(new NullMovementSink(), Session.Events, () => Now, "oracle");
            Walker = OfflineWalker.Create(kit.Dats, world, NullLogSink.Instance, kit.Weenie, kit.Geometry, kit.Animations, id: bodyId, sink: _audit);
            Crash.Doing = $"making the client's body 0x{bodyId:X8}";
            _body = (byte*)((delegate* unmanaged[Cdecl]<uint, uint, int, nint>)image.At(MakeObjectByData))(HumanSetup, bodyId, 1);
            *(nint*)(_body + ObjWeenie) = kit.StubWeenie;
            Assert(((delegate* unmanaged[Thiscall]<byte*, uint, int>)image.At(SetMotionTableId))(_body, OfflineWalker.HumanMotionTableId) != 0, "the client's body takes the human motion table");
            *(double*)image.At(PhysicsCurrentTime) = 0.0;
            *(double*)(_body + ObjUpdateTime) = 0.0;
            _stepBefore = Walker.Physics.UpdateTime;
            Walker.Controller.BodyCommands = OnCall;
            Session.Actions.Move.Bind(Walker.Controller, Walker.Controller.Options.RunByDefault);
            world.UseTime(0.0);
        }

        public OfflineWalker Walker { get; }

        public SimulatedTime Time { get; }

        public GameSession Session { get; }

        public double Now { get; private set; }

        public int Calls { get; private set; }

        /// <summary>Takes both bodies out of their worlds and places both at <paramref name="start"/>; false when the two placements differ or fail.</summary>
        public bool Place(in CellFrame start, string name)
        {
            _name = name;
            LeaveBoth();
            var oursPlaced = Walker.Place(start);
            ViewFrom(_image, _block, start.CellId);
            var p = NewPosition(_image, start.CellId, start.Frame.Origin, start.Frame.Orientation);
            var theirsPlaced = ((delegate* unmanaged[Thiscall]<byte*, byte*, int>)_image.At(EnterWorld))(_body, p) != 0;
            NativeMemory.Free(p);
            _clientInWorld = true;
            var placedSame = oursPlaced == theirsPlaced && Walker.Position == ClientPosition(_body);
            var body = (nint)_body;
            var walker = Walker;
            _tally.Add(placedSame, () => $"{name}: placed retail {theirsPlaced} {Describe(ClientPosition((byte*)body))} ours {oursPlaced} {Describe(walker.Position)}");
            return placedSame && oursPlaced;
        }

        /// <summary>
        /// Lifestone's route walker on this leg, frame by frame until it is done or <paramref name="seconds"/> pass, the two bodies compared after each
        /// frame; false at the first frame they differ.
        /// </summary>
        public bool Walk(INavPathSource source, RouteConfirmer check, NavRunnerOptions options, NavGoal goal, double seconds, string name, Options o, bool quiet = false)
        {
            using var runner = new NavRunner(Session.Actions.Move, new ControllerNavBody(Walker.Controller), source, check, _audit, options, NullLogSink.Instance);
            runner.Start(goal, Now);
            var end = Now + seconds;
            var frame = 0;
            var same = true;
            var callsBefore = Calls;
            while (!runner.IsDone && Now < end)
            {
                frame++;
                Now += 1.0 / LegFps;
                Time.Advance(1.0 / LegFps);
                _stepBefore = Walker.Physics.UpdateTime;
                _clientStepped = false;
                var traced = o.Trace != 0 && frame == o.Trace;
                if (traced)
                {
                    Console.WriteLine($"trace {name} frame {frame}: ours from {Describe(Walker.Position)}, retail from {Describe(ClientPosition(_body))}");
                    TransitionTrace.Sink = Console.WriteLine;
                }

                var ran = Walker.Controller.Tick(Now);
                TransitionTrace.Sink = null;
                *(double*)_image.At(PhysicsCurrentTime) = Now;
                if (ran)
                {
                    Crash.Doing = $"the client's update_object for {name} frame {frame}";
                    Hooks.Enabled = traced;
                    ((delegate* unmanaged[Thiscall]<byte*, void>)_image.At(UpdateObject))(_body);
                    Hooks.Enabled = false;
                    ViewFrom(_image, _block, ClientPosition(_body).CellId);
                }

                _clientStepped = true;
                foreach (var c in _waiting)
                {
                    ToClientBody(c);
                }

                _waiting.Clear();
                runner.Step(Now);
                Session.Tick(Now);
                var ours = Walker.Position;
                var theirs = ClientPosition(_body);
                var at = frame;
                _tally.Add(ours == theirs, () => $"{name} frame {at}: retail {Describe(theirs)} ours {Describe(ours)}");
                if (ours != theirs)
                {
                    same = false;
                    break;
                }
            }

            if (!quiet || !same)
            {
                Console.WriteLine($"{name}: {(runner.IsDone ? runner.State.ToString() : "not done")} in {frame} frames, {Calls - callsBefore} body calls; {(same ? "the same throughout" : "parted")}; ours at {Describe(Walker.Position)}");
            }

            return same;
        }

        public void Dispose()
        {
            Walker.Controller.BodyCommands = null;
            LeaveBoth();
            _audit.Dispose();
            Session.Dispose();
        }

        private void LeaveBoth()
        {
            if (_clientInWorld)
            {
                LeaveClientWorld(_image, _body);
                _clientInWorld = false;
            }

            Walker.Physics.LeaveWorld();
        }

        private void OnCall(BodyCommand c)
        {
            Calls++;
            if (Walker.Physics.UpdateTime != _stepBefore && !_clientStepped)
            {
                _waiting.Add(c);
            }
            else
            {
                ToClientBody(c);
            }
        }

        /// <summary>One of the controller's calls on the client's body, compared by the client's answer where the call answers.</summary>
        private void ToClientBody(in BodyCommand c)
        {
            var image = _image;
            var body = _body;
            Crash.Doing = $"the client's {c.Kind} 0x{c.Motion:X8} for {_name} at {Now:F3} s";
            uint? answer = null;
            switch (c.Kind)
            {
                case BodyCommandKind.DoMotion or BodyCommandKind.StopMotion:
                {
                    var parameters = ClientParameters(image, c.Parameters);
                    answer = ((delegate* unmanaged[Thiscall]<byte*, uint, byte*, int, uint>)image.At(c.Kind == BodyCommandKind.DoMotion ? DoMotionOfObject : StopMotionOfObject))(
                        body, c.Motion, parameters, 0);
                    NativeMemory.Free(parameters);
                    break;
                }

                case BodyCommandKind.StopCompletely:
                    _ = ((delegate* unmanaged[Thiscall]<byte*, int, uint>)image.At(StopCompletelyOfObject))(body, 0); // Lifestone's answers nothing
                    break;
                case BodyCommandKind.CancelMoveTo:
                    ((delegate* unmanaged[Thiscall]<byte*, void>)image.At(CancelMoveToOfObject))(body);
                    break;
                case BodyCommandKind.StopInterpolating:
                    ((delegate* unmanaged[Thiscall]<byte*, void>)image.At(StopInterpolatingOfObject))(body);
                    break;
                case BodyCommandKind.SetHoldRun:
                {
                    var interp = ((delegate* unmanaged[Thiscall]<byte*, nint>)image.At(GetMotionInterp))(body);
                    ((delegate* unmanaged[Thiscall]<nint, int, int, void>)image.At(SetHoldRun))(interp, c.Run ? 1 : 0, 1);
                    break;
                }

                case BodyCommandKind.ChargeJump:
                {
                    var interp = ((delegate* unmanaged[Thiscall]<byte*, nint>)image.At(GetMotionInterp))(body);
                    answer = ((delegate* unmanaged[Thiscall]<nint, uint>)image.At(ChargeJumpOfInterp))(interp);
                    break;
                }

                case BodyCommandKind.Jump:
                {
                    var interp = ((delegate* unmanaged[Thiscall]<byte*, nint>)image.At(GetMotionInterp))(body);
                    var cost = 0;
                    answer = ((delegate* unmanaged[Thiscall]<nint, float, int*, uint>)image.At(JumpOfInterp))(interp, c.Extent, &cost);
                    break;
                }
            }

            if (answer is { } theirs)
            {
                var command = c;
                var name = _name;
                var now = Now;
                _tally.Add(theirs == (uint)c.Result, () => $"{name} at {now:F3} s: {command.Kind} 0x{command.Motion:X8} answered retail {theirs} ours {command.Result}");
            }
        }
    }

    /// <summary>
    /// The client's MovementParameters (0x2C bytes; its constructor 0x00524F80 sets the vtable and the defaults) holding Lifestone's: flags +0x4,
    /// distance to object +0x8, minimum distance +0xC, desired heading +0x10, speed +0x14, fail distance +0x18, walk-run threshold +0x1C, context
    /// +0x20, hold key +0x24, action stamp +0x28 (the offsets MovementParameters::UnPackNet, 0x0052B860, and the constructor store).
    /// </summary>
    private static byte* ClientParameters(RetailImage image, in MovementParameters p)
    {
        var parameters = (byte*)NativeMemory.AllocZeroed(0x40);
        ((delegate* unmanaged[Thiscall]<byte*, void>)image.At(MovementParametersConstructor))(parameters);
        *(uint*)(parameters + 0x4) = (uint)p.Flags;
        *(float*)(parameters + 0x8) = p.DistanceToObject;
        *(float*)(parameters + 0xC) = p.MinDistance;
        *(float*)(parameters + 0x10) = p.DesiredHeading;
        *(float*)(parameters + 0x14) = p.Speed;
        *(float*)(parameters + 0x18) = p.FailDistance;
        *(float*)(parameters + 0x1C) = p.WalkRunThreshold;
        *(uint*)(parameters + 0x20) = p.ContextId;
        *(uint*)(parameters + 0x24) = (uint)p.HoldKeyToApply;
        *(uint*)(parameters + 0x28) = p.ActionStamp;
        return parameters;
    }
}

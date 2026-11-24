using System.Numerics;
using System.Runtime.InteropServices;
using Lifestone.Client.Avatars;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement;
using Lifestone.Data.Animation;
using Lifestone.Data.Motion;
using Lifestone.Data.Physics;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.Transitions;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.World;

namespace Lifestone.RetailOracle;

/// <summary>
/// Lockstep (docs/retail-oracle.md, "Lockstep"): Lifestone's whole walker plays a scene frame by frame, and every transition its body asks for
/// (<see cref="TransitionTrace.Requested"/>) is handed to the client's own body too, from the position the client's body holds; after each frame the
/// two bodies are compared bit for bit. The motion is Lifestone's (the requests are its own); the collision is each side's.
/// </summary>
internal static unsafe partial class Program
{
    private static readonly (string Name, Func<RetailImage, Options, int> Run)[] LockstepVerbs =
    [
        ("lockstep-renald", LockstepRenald),
        ("lockstep-hubs", LockstepHubs),
        ("lockstep-rooms", LockstepRooms),
    ];

    private const uint SetFrameOfObject = 0x00514B90; // CPhysicsObj::set_frame(Frame*)

    /// <summary>
    /// The scene of RenaldCounterStepDatTests: the server's walk-to-use MoveTo (ACE's parameters) from the front room's floor toward Renald the Elder's
    /// point in Holtburg (cell 0xA9B4013F), 3 s at 60 frames a second, in a world with retail's switches.
    /// </summary>
    private static int LockstepRenald(RetailImage image, Options o)
    {
        if (o.Trace != 0)
        {
            InstallStepTrace(image);
        }

        const uint cell = 0xA9B4013F;
        var floorArrival = new Vector3(133.35f, 15.65f, 94.01f);
        var renaldPoint = new Vector3(139.23f, 18.33f, 94.01f);
        var dats = ClientWorld.Dats;
        var geometry = new PhysicsGeometryLibrary(dats);
        var builder = new LandblockCollisionBuilder(dats, geometry);
        var world = new PhysicsWorld(PhysicsCompat.Retail);
        for (var dx = -1; dx <= 1; dx++)
        {
            for (var dy = -1; dy <= 1; dy++)
            {
                world.Attach(builder.Build(LandblockCoord.Holtburg.Offset(dx, dy)!.Value));
            }
        }

        var walker = OfflineWalker.Create(dats, world, NullLogSink.Instance, new OfflinePlayerWeenie(230), geometry, new DatAnimationSource(dats));
        world.UseTime(0.0);
        var heading = (450f - (MathF.Atan2(renaldPoint.Y - floorArrival.Y, renaldPoint.X - floorArrival.X) * 180f / MathF.PI)) % 360f;
        var start = new CellFrame(cell, RetailFrames.SetHeading(new AcFrame(floorArrival, Quaternion.Identity), heading));
        var oursPlaced = walker.Place(start);

        const uint block = 0xA9B4;
        _traceBlock = block;
        LoadLandscape(image, (block << 16) | 1, 1);
        _viewed = 0;
        var body = (byte*)((delegate* unmanaged[Cdecl]<uint, uint, int, nint>)image.At(MakeObjectByData))(HumanSetup, 0x50000001, 1);
        ViewFrom(image, block, cell);
        var p = NewPosition(image, cell, start.Frame.Origin, start.Frame.Orientation);
        var theirsPlaced = ((delegate* unmanaged[Thiscall]<byte*, byte*, int>)image.At(EnterWorld))(body, p) != 0;
        NativeMemory.Free(p);
        Console.WriteLine($"placed: retail {theirsPlaced} {Describe(ClientPosition(body))} ours {oursPlaced} {Describe(walker.Position)}");

        var frames = new Tally("lockstep-renald");
        var desynced = 0;
        var frame = 0;
        TransitionTrace.Requested = (from, to) =>
        {
            var held = ClientPosition(body);
            if (held != from)
            {
                desynced++;
            }

            ViewFrom(image, block, held.CellId);
            Crash.Doing = $"the client's transition in frame {frame}";
            var traced = o.Trace != 0 && frame == o.Trace;
            if (traced)
            {
                Console.WriteLine($"trace frame {frame}: the client from {Describe(held)} to {Describe(to)}");
            }

            Hooks.Enabled = traced;
            var f = NewPosition(image, held.CellId, held.Frame.Origin, held.Frame.Orientation);
            var t = NewPosition(image, to.CellId, to.Frame.Origin, to.Frame.Orientation);
            var transit = ((delegate* unmanaged[Thiscall]<byte*, byte*, byte*, int, nint>)image.At(TransitionTo))(body, f, t, 0);
            if (transit != 0)
            {
                ((delegate* unmanaged[Thiscall]<byte*, nint, void>)image.At(SetPositionFromTransition))(body, transit);
            }
            else
            {
                // As CPhysicsObj::UpdateObjectInternal does when no position is valid: the object only turns.
                var turned = ClientFrame(image, to.Frame.Orientation, held.Frame.Origin);
                ((delegate* unmanaged[Thiscall]<byte*, byte*, void>)image.At(SetFrameOfObject))(body, turned);
                NativeMemory.Free(turned);
            }

            Hooks.Enabled = false;
            NativeMemory.Free(f);
            NativeMemory.Free(t);
        };

        Assert(walker.Physics.Weenie!.TryGetRunRate(out var runRate), "the walker has a run rate");
        var parameters = new MovementParameters() with { Flags = MovementParameters.DefaultFlags | MovementParameterFlags.CanCharge, WalkRunThreshold = 1f };
        var moveTo = new WireMovement(WireMovementType.MoveToPosition, MotionCommandTable.ToWire(MotionCommands.NonCombat), false, false, default,
            MoveTo: new WireMoveTo(0, new CellFrame(cell, new AcFrame(renaldPoint, Quaternion.Identity)), parameters, runRate));
        Assert(((IPlayerMovementBody)walker.Body).ApplyServerMovement(moveTo, [], autonomous: false, out _) == MovementUnpackResult.Applied, "the MoveTo applies");
        var now = 0.0;
        var lastOurs = walker.Position.Frame.Origin.Z;
        var lastTheirs = ClientPosition(body).Frame.Origin.Z;
        while (now < 3.0)
        {
            frame++;
            now += 1.0 / 60.0;
            if (o.Trace != 0 && frame == o.Trace)
            {
                Console.WriteLine($"trace frame {frame}: ours from {Describe(walker.Position)}");
                TransitionTrace.Sink = Console.WriteLine;
            }

            var before = walker.Position.Frame.Origin;
            walker.Controller.Tick(now);
            TransitionTrace.Sink = null;
            var ours = walker.Position;
            var theirs = ClientPosition(body);
            var transient = *(uint*)(body + ObjTransient);
            var same = ours == theirs && walker.OnGround == ((transient & 3) == 3);
            var at = frame;
            if (o.Trace == 0xFFFF)
            {
                Console.WriteLine($"frame {frame}: moved {Vector3.Distance(before, ours.Frame.Origin):R} to {Describe(ours)}");
            }

            frames.Add(same, () => $"frame {at}: retail {Describe(theirs)} ground {(transient & 3) == 3} ours {Describe(ours)} ground {walker.OnGround}");
            if (ours.Frame.Origin.Z - lastOurs > 0.04f || theirs.Frame.Origin.Z - lastTheirs > 0.04f)
            {
                Console.WriteLine($"frame {frame}: rise retail {theirs.Frame.Origin.Z - lastTheirs:R} ours {ours.Frame.Origin.Z - lastOurs:R}");
            }

            lastOurs = ours.Frame.Origin.Z;
            lastTheirs = theirs.Frame.Origin.Z;
        }

        TransitionTrace.Requested = null;
        Console.WriteLine($"end: retail {Describe(ClientPosition(body))} ours {Describe(walker.Position)}; requests from a position the client's body did not hold: {desynced}");
        LeaveClientWorld(image, body);
        return frames.Report();
    }

    /// <summary>The client body's <c>m_position</c>: its cell and frame.</summary>
    private static CellFrame ClientPosition(byte* body)
    {
        var frame = body + ObjPosition + 8;
        return new CellFrame(*(uint*)(body + ObjPosition + 4), new AcFrame(*(Vector3*)(frame + 0x34), new Quaternion(*(float*)(frame + 4), *(float*)(frame + 8), *(float*)(frame + 12), *(float*)frame)));
    }

    private static string Describe(CellFrame p) =>
        $"0x{p.CellId:X8} {V(p.Frame.Origin)} q ({p.Frame.Orientation.W:R}, {p.Frame.Orientation.X:R}, {p.Frame.Orientation.Y:R}, {p.Frame.Orientation.Z:R})";

    private static void Assert(bool condition, string what)
    {
        if (!condition)
        {
            throw new InvalidOperationException($"lockstep: {what} failed");
        }
    }
}

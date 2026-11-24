using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Lifestone.Client.Avatars;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement;
using Lifestone.Data.Animation;
using Lifestone.Data.Motion;
using Lifestone.Data.Physics;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.Objects;
using Lifestone.Data.Physics.Transitions;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.World;

namespace Lifestone.RetailOracle;

/// <summary>
/// The motion model (docs/retail-oracle.md, "Motion"): Lifestone's walker and the client's own body each move themselves from the same motion
/// command, frame by frame, and are compared bit for bit. The client's body has its own motion table (<c>CPhysicsObj::SetMotionTableID</c>), its own
/// movement manager and motion interpreter, and a stub weenie that answers as Lifestone's <see cref="OfflinePlayerWeenie"/> does; its clock is
/// PhysicsTimer's current time (the double at 0x008379A8), set each frame as <c>CPhysics::UseTime</c> sets it, and <c>CPhysicsObj::update_object</c>
/// (0x00516810) runs on the frames Lifestone's 30 Hz gate passes.
/// </summary>
internal static unsafe partial class Program
{
    private static readonly (string Name, Func<RetailImage, Options, int> Run)[] MotionVerbs =
    [
        ("motion-walk", (i, o) => MotionScene(i, o, "motion-walk", [new(0, MotionStep.Do, MotionCommands.WalkForward)])),
        ("motion-run", (i, o) => MotionScene(i, o, "motion-run", [new(0, MotionStep.HoldRun, 0), new(0, MotionStep.Do, MotionCommands.WalkForward)])),
        ("motion-turn", (i, o) => MotionScene(i, o, "motion-turn", [new(0, MotionStep.Do, MotionCommands.TurnRight)])),
        ("motion-run-turn", (i, o) => MotionScene(i, o, "motion-run-turn",
            [new(0, MotionStep.HoldRun, 0), new(0, MotionStep.Do, MotionCommands.WalkForward), new(30, MotionStep.Do, MotionCommands.TurnLeft)])),
        ("motion-run-stop", (i, o) => MotionScene(i, o, "motion-run-stop",
            [new(0, MotionStep.HoldRun, 0), new(0, MotionStep.Do, MotionCommands.WalkForward), new(60, MotionStep.Stop, MotionCommands.WalkForward)])),
        ("motion-back-side", (i, o) => MotionScene(i, o, "motion-back-side",
            [new(0, MotionStep.Do, MotionCommands.WalkBackwards), new(40, MotionStep.Stop, MotionCommands.WalkBackwards), new(40, MotionStep.Do, MotionCommands.SideStepRight)])),

        // The server's MoveToPosition (type 7). motion-moveto: 10 m at 60 degrees right of her facing, with lockstep-renald's parameters (run past
        // 1 m). motion-moveto-walk: 3 m at 40 degrees left with the default parameters (a walk inside the 15 m threshold). motion-moveto-use: 8 m
        // at 120 degrees right with ACE's walk-to-use parameters (Player.MoveTo in WorldObjects/Player_Move.cs: charge, fail-walk, final heading,
        // sticky and move-away; threshold 1 m, speed 1.5, fail distance 15 m), the final heading 90 degrees right of her start.
        ("motion-moveto", (i, o) => MotionScene(i, o, "motion-moveto",
            [new(0, MotionStep.MoveTo, 0, new(10f, 60f, MovementParameters.DefaultFlags | MovementParameterFlags.CanCharge, WalkRunThreshold: 1f))], frames: 300)),
        ("motion-moveto-walk", (i, o) => MotionScene(i, o, "motion-moveto-walk",
            [new(0, MotionStep.MoveTo, 0, new(3f, -40f, MovementParameters.DefaultFlags))], frames: 300)),
        ("motion-moveto-use", (i, o) => MotionScene(i, o, "motion-moveto-use",
            [new(0, MotionStep.MoveTo, 0, new(8f, 120f, MovementParameters.DefaultFlags | MovementParameterFlags.CanCharge | MovementParameterFlags.FailWalk
                | MovementParameterFlags.UseFinalHeading | MovementParameterFlags.Sticky | MovementParameterFlags.MoveAway,
                Speed: 1.5f, WalkRunThreshold: 1f, FailDistance: 15f, FinalHeading: 90f))], frames: 360)),

        // The server's MoveToObject (type 6) to a person standing still (a human body in both worlds, in the client's object maintainer).
        // motion-moveto-object: 8 m at 60 degrees right with ACE's Creature.MoveToObject (WorldObjects/Creature.cs: the default parameters,
        // within 0.6 m, and SetWalkRunThreshold's charge from 7.5 m). motion-moveto-object-walk: 4 m at 30 degrees left, inside 7.5 m, so no
        // charge. motion-moveto-object-use: 6 m at 100 degrees right with ACE's Player.MoveTo (Player_Move.cs: charge, fail-walk, final
        // heading, sticky and move-away; threshold 1 m, speed 1.5, fail distance 15 m).
        ("motion-moveto-object", (i, o) => MotionScene(i, o, "motion-moveto-object",
            [new(0, MotionStep.MoveTo, 0, new(0f, 0f, MovementParameters.DefaultFlags | MovementParameterFlags.CanCharge, ToObject: true))],
            frames: 300, target: new(8f, 60f))),
        ("motion-moveto-object-walk", (i, o) => MotionScene(i, o, "motion-moveto-object-walk",
            [new(0, MotionStep.MoveTo, 0, new(0f, 0f, MovementParameters.DefaultFlags, ToObject: true))], frames: 300, target: new(4f, -30f))),
        ("motion-moveto-object-use", (i, o) => MotionScene(i, o, "motion-moveto-object-use",
            [new(0, MotionStep.MoveTo, 0, new(0f, 0f, MovementParameters.DefaultFlags | MovementParameterFlags.CanCharge | MovementParameterFlags.FailWalk
                | MovementParameterFlags.UseFinalHeading | MovementParameterFlags.Sticky | MovementParameterFlags.MoveAway,
                Speed: 1.5f, WalkRunThreshold: 1f, FailDistance: 15f, ToObject: true))], frames: 300, target: new(6f, 100f))),

        // The server's TurnToObject (type 8, ACE's Creature.TurnToObject: the default parameters) to a person 5 m away at 150 degrees right,
        // and its TurnToHeading (type 9) to 135 degrees right of her facing.
        ("motion-turnto-object", (i, o) => MotionScene(i, o, "motion-turnto-object",
            [new(0, MotionStep.TurnTo, 0, TurnTo: new(0f, MovementParameters.DefaultFlags, ToObject: true))], frames: 150, target: new(5f, 150f))),
        ("motion-turnto-heading", (i, o) => MotionScene(i, o, "motion-turnto-heading",
            [new(0, MotionStep.TurnTo, 0, TurnTo: new(135f, MovementParameters.DefaultFlags))], frames: 150)),

        // Jumps (CMotionInterp::jump with the jump bar's extent): standing at a full bar, walking at a fifth, running at half.
        ("motion-jump", (i, o) => MotionScene(i, o, "motion-jump", [new(10, MotionStep.Jump, 0, Extent: 1f)], frames: 150)),
        ("motion-walk-jump", (i, o) => MotionScene(i, o, "motion-walk-jump",
            [new(0, MotionStep.Do, MotionCommands.WalkForward), new(20, MotionStep.Jump, 0, Extent: 0.2f)], frames: 150)),
        ("motion-run-jump", (i, o) => MotionScene(i, o, "motion-run-jump",
            [new(0, MotionStep.HoldRun, 0), new(0, MotionStep.Do, MotionCommands.WalkForward), new(30, MotionStep.Jump, 0, Extent: 0.5f)], frames: 180)),

        // Standing long jumps (CMotionInterp::charge_jump, 0x00528DD0): the jump key goes down while she stands still, a direction is held
        // through the charge (recorded, not played), and the jump carries her that way: running forward, walking forward, and to the side.
        ("motion-long-jump", (i, o) => MotionScene(i, o, "motion-long-jump",
            [new(0, MotionStep.HoldRun, 0), new(5, MotionStep.ChargeJump, 0), new(10, MotionStep.Do, MotionCommands.WalkForward),
                new(40, MotionStep.Jump, 0, Extent: 0.6f)], frames: 180)),
        ("motion-long-jump-walk", (i, o) => MotionScene(i, o, "motion-long-jump-walk",
            [new(5, MotionStep.ChargeJump, 0), new(10, MotionStep.Do, MotionCommands.WalkForward), new(50, MotionStep.Jump, 0, Extent: 1f)], frames: 180)),
        ("motion-long-jump-side", (i, o) => MotionScene(i, o, "motion-long-jump-side",
            [new(5, MotionStep.ChargeJump, 0), new(10, MotionStep.Do, MotionCommands.SideStepRight), new(30, MotionStep.Jump, 0, Extent: 0.4f)], frames: 150)),
    ];

    /// <summary>What a scene's command does: hold the run key, start a motion, or stop one.</summary>
    private enum MotionStep
    {
        HoldRun,
        Do,
        Stop,
        MoveTo,
        TurnTo,
        ChargeJump,
        Jump,
    }

    /// <summary>A command of a scene: at <paramref name="Frame"/> (0 before the first), on both bodies; a jump's bar is <paramref name="Extent"/>.</summary>
    private readonly record struct MotionCommand(int Frame, MotionStep Step, uint Motion, MoveToSpec? MoveTo = null, float Extent = 0f, TurnToSpec? TurnTo = null);

    private const uint JumpOfInterp = 0x00529390; // CMotionInterp::jump(float extent, int* stamina_cost) -> uint
    private const uint ChargeJumpOfInterp = 0x00528DD0; // CMotionInterp::charge_jump() -> uint

    /// <summary>
    /// A server MoveTo: a MoveToPosition to the point <paramref name="Distance"/> metres away at <paramref name="Bearing"/> degrees right of her
    /// facing (at her height), or with <paramref name="ToObject"/> a MoveToObject to the scene's target; with these parameters.
    /// <paramref name="FinalHeading"/> is degrees right of her facing at the start.
    /// </summary>
    private readonly record struct MoveToSpec(
        float Distance, float Bearing, MovementParameterFlags Flags, float Speed = 1f, float WalkRunThreshold = 15f, float FailDistance = float.MaxValue,
        float FinalHeading = 0f, bool ToObject = false);

    /// <summary>
    /// A server TurnTo: a TurnToHeading to <paramref name="Bearing"/> degrees right of her facing, or with <paramref name="ToObject"/> a TurnToObject
    /// to the scene's target.
    /// </summary>
    private readonly record struct TurnToSpec(float Bearing, MovementParameterFlags Flags, float Speed = 1f, bool ToObject = false);

    /// <summary>Where a scene's target stands: <paramref name="Distance"/> metres from her start at <paramref name="Bearing"/> degrees right of her facing.</summary>
    private readonly record struct TargetSpec(float Distance, float Bearing);

    /// <summary>A scene's target in both worlds: a human body standing still, with no weenie and no motion table.</summary>
    private sealed class SceneTarget(uint id, PhysicsObj ours, nint theirs)
    {
        public uint Id { get; } = id;

        public PhysicsObj Ours { get; } = ours;

        public byte* Theirs { get; } = (byte*)theirs;
    }

    private const uint UnpackMovementOfObject = 0x00512B10; // CPhysicsObj::unpack_movement(void** addr, uint size)

    /// <summary>
    /// The body of a MoveToPosition MovementData as the server writes it (ACE MovementData.Write; MovementDataCodec reads it): u8 type 7, u8 motion
    /// flags, u16 stance, the origin (u32 cell, three f32), the 28-byte parameters (MovementParameters::UnPackNet, 11.6096 0x0052B860), f32 run rate.
    /// </summary>
    /// <remarks>A MoveToObject (type 6) has the target's id before the origin, 56 bytes in all.</remarks>
    private static byte[] MoveToBytes(ushort stance, in WireMoveTo moveTo, bool toObject)
    {
        var bytes = new byte[toObject ? 56 : 52];
        using var writer = new BinaryWriter(new MemoryStream(bytes));
        writer.Write((byte)(toObject ? WireMovementType.MoveToObject : WireMovementType.MoveToPosition));
        writer.Write((byte)0);
        writer.Write(stance);
        if (toObject)
        {
            writer.Write(moveTo.TargetId);
        }

        writer.Write(moveTo.Origin.CellId);
        writer.Write(moveTo.Origin.Frame.Origin.X);
        writer.Write(moveTo.Origin.Frame.Origin.Y);
        writer.Write(moveTo.Origin.Frame.Origin.Z);
        var p = moveTo.Parameters;
        writer.Write((uint)p.Flags);
        writer.Write(p.DistanceToObject);
        writer.Write(p.MinDistance);
        writer.Write(p.FailDistance);
        writer.Write(p.Speed);
        writer.Write(p.WalkRunThreshold);
        writer.Write(p.DesiredHeading);
        writer.Write(moveTo.RunRate);
        Assert(writer.BaseStream.Position == bytes.Length, "the MoveTo body fills its bytes");
        return bytes;
    }

    /// <summary>
    /// The body of a TurnToObject (8) or TurnToHeading (9) MovementData as the server writes it (ACE TurnToObject.Write and TurnToParameters.Write):
    /// u8 type, u8 motion flags, u16 stance; for type 8 the target's id and the heading to use when it is unknown; then u32 flags, f32 speed, f32
    /// desired heading (MovementParameters::UnPackNet, 11.6096 0x0052B860).
    /// </summary>
    private static byte[] TurnToBytes(ushort stance, in WireTurnTo turnTo, bool toObject)
    {
        var bytes = new byte[toObject ? 24 : 16];
        using var writer = new BinaryWriter(new MemoryStream(bytes));
        writer.Write((byte)(toObject ? WireMovementType.TurnToObject : WireMovementType.TurnToHeading));
        writer.Write((byte)0);
        writer.Write(stance);
        if (toObject)
        {
            writer.Write(turnTo.TargetId);
            writer.Write(turnTo.ObjectHeading);
        }

        writer.Write((uint)turnTo.Parameters.Flags);
        writer.Write(turnTo.Parameters.Speed);
        writer.Write(turnTo.Parameters.DesiredHeading);
        Assert(writer.BaseStream.Position == bytes.Length, "the TurnTo body fills its bytes");
        return bytes;
    }

    /// <summary>Hands <paramref name="bytes"/> to the client's <c>CPhysicsObj::unpack_movement</c> and checks it read them all.</summary>
    private static void UnpackOnClient(RetailImage image, Tally tally, byte* body, byte[] bytes, int sample, string what)
    {
        var buffer = (byte*)NativeMemory.Alloc((nuint)bytes.Length);
        bytes.CopyTo(new Span<byte>(buffer, bytes.Length));
        var cursor = buffer;
        Crash.Doing = $"the client's {what} in sample {sample}";
        ((delegate* unmanaged[Thiscall]<byte*, byte**, uint, void>)image.At(UnpackMovementOfObject))(body, &cursor, (uint)bytes.Length);
        var read = (int)(cursor - buffer);
        NativeMemory.Free(buffer);
        tally.Add(read == bytes.Length, () => $"sample {sample}: the client read {read} of the {what}'s {bytes.Length} bytes");
    }

    private const uint StopMotionOfObject = 0x00510BA0; // CPhysicsObj::StopMotion(uint motion, MovementParameters*, int send_event) -> uint

    /// <summary>One command on both bodies, compared by its answer; a MoveTo is placed from <paramref name="start"/>, facing <paramref name="heading"/>.</summary>
    private static void Apply(
        RetailImage image, Tally tally, OfflineWalker walker, byte* body, in MotionCommand command, int sample, in CellFrame start, float heading, float runRate,
        SceneTarget? target)
    {
        var stance = MotionCommandTable.ToWire(MotionCommands.NonCombat);
        if (command.MoveTo is { } spec)
        {
            Assert(!spec.ToObject || target is not null, "a MoveTo to an object has the scene's target");
            var toward = (heading + spec.Bearing) * MathF.PI / 180f;
            var point = start.Frame.Origin + (spec.Distance * new Vector3(MathF.Sin(toward), MathF.Cos(toward), 0f));
            var moveParameters = MovementParameters.FromMoveToWire(
                (uint)spec.Flags, 0.6f, 0f, spec.FailDistance, spec.Speed, spec.WalkRunThreshold, (heading + spec.FinalHeading + 360f) % 360f);

            // ACE's Motion for a MoveToObject carries the target's location (Entity/Motion.cs).
            var moveTo = spec.ToObject
                ? new WireMoveTo(target!.Id, target.Ours.Position, moveParameters, runRate)
                : new WireMoveTo(0, new CellFrame(start.CellId, new AcFrame(point, Quaternion.Identity)), moveParameters, runRate);
            var type = spec.ToObject ? WireMovementType.MoveToObject : WireMovementType.MoveToPosition;
            var applied = ((IPlayerMovementBody)walker.Body).ApplyServerMovement(
                new WireMovement(type, stance, false, false, default, MoveTo: moveTo), [], autonomous: false, out _);
            tally.Add(applied == MovementUnpackResult.Applied, () => $"sample {sample}: our {type} answered {applied}");
            UnpackOnClient(image, tally, body, MoveToBytes(stance, moveTo, spec.ToObject), sample, type.ToString());
            return;
        }

        if (command.TurnTo is { } turn)
        {
            Assert(!turn.ToObject || target is not null, "a TurnTo to an object has the scene's target");

            // ACE's Motion for a TurnToObject leaves its DesiredHeading 0, which the message carries in both places.
            var turnParameters = MovementParameters.FromTurnToWire((uint)turn.Flags, turn.Speed, turn.ToObject ? 0f : (heading + turn.Bearing) % 360f);
            var turnTo = new WireTurnTo(turn.ToObject ? target!.Id : 0, 0f, turnParameters);
            var type = turn.ToObject ? WireMovementType.TurnToObject : WireMovementType.TurnToHeading;
            var applied = ((IPlayerMovementBody)walker.Body).ApplyServerMovement(
                new WireMovement(type, stance, false, false, default, TurnTo: turnTo), [], autonomous: false, out _);
            tally.Add(applied == MovementUnpackResult.Applied, () => $"sample {sample}: our {type} answered {applied}");
            UnpackOnClient(image, tally, body, TurnToBytes(stance, turnTo, turn.ToObject), sample, type.ToString());
            return;
        }

        if (command.Step == MotionStep.Jump)
        {
            var oursJump = walker.Jump(command.Extent);
            var interp = ((delegate* unmanaged[Thiscall]<byte*, nint>)image.At(GetMotionInterp))(body);
            var cost = 0;
            Crash.Doing = $"the client's jump in sample {sample}";
            var theirsJump = ((delegate* unmanaged[Thiscall]<nint, float, int*, uint>)image.At(JumpOfInterp))(interp, command.Extent, &cost);
            var jumped = command;
            tally.Add((uint)oursJump == theirsJump, () => $"sample {sample}: the jump at frame {jumped.Frame} answered retail {theirsJump} ours {oursJump}");
            return;
        }

        if (command.Step == MotionStep.ChargeJump)
        {
            var oursCharge = walker.Motion.ChargeJump();
            var interp = ((delegate* unmanaged[Thiscall]<byte*, nint>)image.At(GetMotionInterp))(body);
            Crash.Doing = $"the client's charge_jump in sample {sample}";
            var theirsCharge = ((delegate* unmanaged[Thiscall]<nint, uint>)image.At(ChargeJumpOfInterp))(interp);
            var charged = command;
            tally.Add((uint)oursCharge == theirsCharge, () => $"sample {sample}: the charge at frame {charged.Frame} answered retail {theirsCharge} ours {oursCharge}");
            return;
        }

        if (command.Step == MotionStep.HoldRun)
        {
            walker.SetHoldRun(true);
            var minterp = ((delegate* unmanaged[Thiscall]<byte*, nint>)image.At(GetMotionInterp))(body);
            ((delegate* unmanaged[Thiscall]<nint, int, int, void>)image.At(SetHoldRun))(minterp, 1, 1);
            return;
        }

        var ours = command.Step == MotionStep.Do ? walker.DoMotion(command.Motion) : walker.StopMotion(command.Motion);
        var parameters = (byte*)NativeMemory.AllocZeroed(0x40);
        ((delegate* unmanaged[Thiscall]<byte*, void>)image.At(MovementParametersConstructor))(parameters);
        Crash.Doing = $"the client's {command.Step} 0x{command.Motion:X8} in sample {sample}";
        var theirs = ((delegate* unmanaged[Thiscall]<byte*, uint, byte*, int, uint>)image.At(command.Step == MotionStep.Do ? DoMotionOfObject : StopMotionOfObject))(
            body, command.Motion, parameters, 0);
        NativeMemory.Free(parameters);
        var at = command;
        tally.Add((uint)ours == theirs, () => $"sample {sample}: {at.Step} 0x{at.Motion:X8} at frame {at.Frame} answered retail {theirs} ours {ours}");
    }

    private const uint PhysicsCurrentTime = 0x008379A8; // PhysicsTimer's current time (a double), read by CPhysicsObj::update_object
    private const uint UpdateObject = 0x00516810; // CPhysicsObj::update_object
    private const uint SetMotionTableId = 0x00513280; // CPhysicsObj::SetMotionTableID(uint) -> int
    private const uint DoMotionOfObject = 0x00510AF0; // CPhysicsObj::DoMotion(uint motion, MovementParameters*, int send_event) -> uint
    private const uint MovementParametersConstructor = 0x00524F80;
    private const uint SetHoldRun = 0x00529780; // CMotionInterp::set_hold_run
    private const uint GetMotionInterp = 0x00512B90; // CPhysicsObj::get_minterp -> CMotionInterp*
    private const int ObjWeenie = 0x12C, ObjUpdateTime = 0xD8;

    /// <summary>
    /// A stub of the client's weenie (ACCWeenieObject's vtable 0x007E4F70 has 35 slots) that answers as <see cref="OfflinePlayerWeenie"/>: a player,
    /// the player, a creature, not a player killer, not impenetrable, not a hook, a storage or a corpse, and its run rate. It bypasses housing
    /// barriers (slot 18), as Lifestone's cells admit everyone (PhysCell.CheckEntryRestrictions, TODO(physics) housing barriers): the oracle's
    /// world holds no house objects. The jump slots (12 InqJumpVelocity, 15 CanJump, 16 JumpStaminaCost) ask <paramref name="answers"/> itself.
    /// Every other slot is a trap that names it.
    /// </summary>
    private static byte* StubWeenie(OfflinePlayerWeenie answers, float runRate)
    {
        _stubAnswers = answers;
        var jumpVelocity = (uint)(nint)(delegate* unmanaged[Cdecl]<float, float*, int>)&WeenieJumpVelocity;
        var canJump = (uint)(nint)(delegate* unmanaged[Cdecl]<float, int>)&WeenieCanJump;
        var staminaCost = (uint)(nint)(delegate* unmanaged[Cdecl]<float, int*, int>)&WeenieJumpStaminaCost;
        const int slots = 35;
        var vtable = (nint*)NativeMemory.AllocZeroed(slots * (nuint)sizeof(nint));
        for (var i = 0; i < slots; i++)
        {
            byte[] code = i switch
            {
                4 or 5 or 11 or 18 => [0xB8, 1, 0, 0, 0, 0xC3], // IsPlayer, IsThePlayer, IsCreature, CanBypassMoveRestrictions: mov eax, 1; ret
                8 or 9 or 10 or 29 or 30 or 31 => [0x33, 0xC0, 0xC3], // IsPK, IsPKLite, IsImpenetrable, IsHook, IsStorage, IsCorpse: xor eax, eax; ret
                13 => [0x8B, 0x44, 0x24, 0x04, 0xC7, 0x00, .. BitConverter.GetBytes(runRate), 0xB8, 1, 0, 0, 0, 0xC2, 4, 0], // InqRunRate(float*)
                19 or 21 => [0xB8, 1, 0, 0, 0, 0xC2, 4, 0], // DoCollision (ACCWeenieObject's 0x0058D1D0 answers 1; its default script only plays)
                20 => [0xB8, 1, 0, 0, 0, 0xC2, 4, 0], // DoCollision with an object (ACCWeenieObject keeps CWeenieObject's 0x0052CDD0: answers 1)
                22 => [0xC2, 4, 0], // DoCollisionEnd (ACCWeenieObject keeps CWeenieObject's 0x00509420: does nothing)
                12 => TwoArgumentThunk(jumpVelocity), // InqJumpVelocity(float extent, float* v)
                15 => [0x8B, 0x44, 0x24, 0x04, 0x50, 0xB8, .. BitConverter.GetBytes(canJump), 0xFF, 0xD0, 0x83, 0xC4, 0x04, 0xC2, 4, 0], // CanJump(float extent)
                16 => TwoArgumentThunk(staminaCost), // JumpStaminaCost(float extent, int* cost)
                _ => [0x68, .. BitConverter.GetBytes(i), 0xB8, .. BitConverter.GetBytes((uint)(nint)(delegate* unmanaged[Cdecl]<int, void>)&WeenieTrap), 0xFF, 0xD0],
            };
            var stub = (byte*)RetailImage.AllocateCode(32);
            code.CopyTo(new Span<byte>(stub, code.Length));
            vtable[i] = (nint)stub;
        }

        var weenie = (byte*)NativeMemory.AllocZeroed(0x100);
        *(nint**)weenie = vtable;
        return weenie;
    }

    private const uint ObjectMaintOfObjects = 0x00844D64; // the maintainer CPhysicsObj::GetObjectA (0x0050FF60) asks, which ClientWorld.Install sets
    private const uint AddToObjectTable = 0x00508810; // CObjectMaint's insert into its object table (CPhysicsObj*)
    private const int MaintTableMask = 0x88, MaintTableShift = 0x8C, MaintTableBuckets = 0x90, ObjHashNext = 0x4, ObjId = 0x8;

    /// <summary>
    /// The client's object maintainer (ClientWorld.Install makes it as SmartBox::InitInternal does), through which <c>CPhysicsObj::GetObjectA</c>
    /// finds a scene's target and the target finds her to report to. Only the scenes with a target put their bodies in its object table.
    /// </summary>
    private static byte* ClientObjectMaint(RetailImage image)
    {
        var maint = *(byte**)image.At(ObjectMaintOfObjects);
        Assert(maint != null, "the client has its object maintainer");
        return maint;
    }

    /// <summary>Adds a body to the maintainer's object table (the client's own insert, 0x00508810).</summary>
    private static void AddToClientObjects(RetailImage image, byte* maint, byte* body) =>
        ((delegate* unmanaged[Thiscall]<byte*, byte*, void>)image.At(AddToObjectTable))(maint, body);

    /// <summary>
    /// Takes a body out of the maintainer's object table: the inverse of the insert at 0x00508810, which links the body at the head of its
    /// bucket ((id &gt;&gt; shift) ^ id) &amp; mask through the body's +0x4 and counts nothing. The client's own removal (<c>CObjectMaint::DeleteObject</c>,
    /// 0x00508F30) destroys the object, which the oracle's bodies outlive.
    /// </summary>
    private static void RemoveFromClientObjects(byte* maint, byte* body)
    {
        var id = *(uint*)(body + ObjId);
        var bucket = ((id >> (*(int*)(maint + MaintTableShift) & 31)) ^ id) & *(uint*)(maint + MaintTableMask);
        var link = &(*(byte***)(maint + MaintTableBuckets))[bucket];
        while (*link != null)
        {
            if (*link == body)
            {
                *link = *(byte**)(body + ObjHashNext);
                *(byte**)(body + ObjHashNext) = null;
                return;
            }

            link = (byte**)(*link + ObjHashNext);
        }

        Assert(false, $"body 0x{id:X8} is in the client's object table");
    }

    /// <summary>Entry traces of the client's MoveToManager (11.6096), for `--trace`: what it begins, handles, stops and starts.</summary>
    private static void InstallMoveToTrace(RetailImage image)
    {
        Hooks.Install(image, 0x0052B390, 6, r => Console.WriteLine("  MoveToManager::UseTime"));
        Hooks.Install(image, 0x0052A990, 6, r => Console.WriteLine("  MoveToManager::HandleMoveToPosition"));
        Hooks.Install(image, 0x0052ACD0, 6, r => Console.WriteLine("  MoveToManager::HandleTurnToHeading"));
        Hooks.Install(image, 0x0052A8C0, 6, r => Console.WriteLine("  MoveToManager::BeginNextNode"));
        Hooks.Install(image, 0x0052A1D0, 6, r => Console.WriteLine("  MoveToManager::CleanUp"));
        Hooks.Install(image, 0x0052A610, 6, r => Console.WriteLine("  MoveToManager::BeginMoveForward"));
        Hooks.Install(image, 0x0052A7A0, 6, r => Console.WriteLine("  MoveToManager::BeginTurnToHeading"));
        Hooks.Install(image, 0x00529C20, 9, r => Console.WriteLine($"  MoveToManager::_DoMotion(0x{r.Arg(0):X8})"));
        Hooks.Install(image, 0x00529C90, 9, r => Console.WriteLine($"  MoveToManager::_StopMotion(0x{r.Arg(0):X8})"));
        Hooks.Install(image, 0x00514C60, 6, r => Console.WriteLine($"  CPhysicsObj::set_heading({BitConverter.Int32BitsToSingle((int)r.Arg(0)):R})"));
    }

    /// <summary>A thiscall slot of two stack arguments (ret 8) that hands them to the cdecl function at <paramref name="function"/>.</summary>
    private static byte[] TwoArgumentThunk(uint function) =>
        [0x8B, 0x44, 0x24, 0x08, 0x50, 0x8B, 0x44, 0x24, 0x08, 0x50, 0xB8, .. BitConverter.GetBytes(function), 0xFF, 0xD0, 0x83, 0xC4, 0x08, 0xC2, 8, 0];

    private static OfflinePlayerWeenie? _stubAnswers;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int WeenieJumpVelocity(float extent, float* velocity)
    {
        var known = _stubAnswers!.TryGetJumpVelocity(extent, out var v);
        *velocity = v;
        return known ? 1 : 0;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int WeenieCanJump(float extent) => _stubAnswers!.CanJump(extent) ? 1 : 0;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int WeenieJumpStaminaCost(float extent, int* cost)
    {
        var known = _stubAnswers!.TryGetJumpStaminaCost(extent, out var c);
        *cost = c;
        return known ? 1 : 0;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void WeenieTrap(int slot)
    {
        Console.Out.Flush();
        Console.Error.WriteLine($"the client called its weenie's slot {slot}, which the stub does not answer yet (while {Crash.Doing})");
        Environment.Exit(3);
    }

    /// <summary>
    /// A scene of <paramref name="script"/>'s commands on both bodies, for <paramref name="frames"/> frames at 60 a second from the world walk's open-ground starts (its
    /// slope and landblock-edge moves, two a block, `--samples` blocks) facing their way; every frame the two bodies are compared.
    /// </summary>
    private static int MotionScene(RetailImage image, Options o, string name, MotionCommand[] script, int frames = 120, TargetSpec? target = null)
    {
        var tally = new Tally(name);
        if (o.Trace != 0)
        {
            InstallStepTrace(image);
            InstallMoveToTrace(image);
        }

        var dats = ClientWorld.Dats;
        var geometry = new PhysicsGeometryLibrary(dats);
        var builder = new LandblockCollisionBuilder(dats, geometry);
        var weenie = new OfflinePlayerWeenie(OfflinePlayerWeenie.PlaceholderRunSkill);
        Assert(weenie.TryGetRunRate(out var runRate), "the walker's weenie has a run rate");
        var stubWeenie = StubWeenie(weenie, runRate); // one a scene: each of its code stubs takes a 64 KB VirtualAlloc of the 32-bit address space
        var human = PhysicsSetup.Load(dats, OfflineWalker.HumanSetupId, geometry);
        Assert(human is not null, "the human Setup loads");
        var maint = target is null ? null : ClientObjectMaint(image);
        var repo = Path.GetDirectoryName(Path.GetDirectoryName(o.Client))!;
        var blocks = 0;
        var sample = 0;
        foreach (var line in File.ReadLines(Path.Combine(repo, "cache", "world-walk", "sw2-moves", "results.jsonl")))
        {
            if (blocks++ >= o.Samples)
            {
                break;
            }

            using var doc = System.Text.Json.JsonDocument.Parse(line);
            var block = Convert.ToUInt32(doc.RootElement.GetProperty("id").GetString(), 16);
            var coord = new LandblockCoord((byte)(block >> 8), (byte)(block & 0xFF));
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

            // Two of the block's moves that start on open ground (a slope or a landblock edge, in a land cell), each walked from its start along
            // its way, facing it.
            var starts = doc.RootElement.GetProperty("moves").EnumerateArray()
                .Where(m => (m.GetProperty("cell").GetUInt32() & 0xFFFF) < 0x100 && m.GetProperty("kind").GetString() is "slope" or "landblock-edge")
                .Take(2).ToArray();
            foreach (var move in starts)
            {
                sample++;
                if (o.Sample != 0 && sample != o.Sample)
                {
                    continue;
                }

                var cell = move.GetProperty("cell").GetUInt32();
                var at = new Vector3(move.GetProperty("x").GetSingle(), move.GetProperty("y").GetSingle(), move.GetProperty("z").GetSingle());
                var heading = (450f - (MathF.Atan2(move.GetProperty("dy").GetSingle(), move.GetProperty("dx").GetSingle()) * 180f / MathF.PI)) % 360f;

                var bodyId = 0x50000100u + (uint)sample;
                var walker = OfflineWalker.Create(dats, world, NullLogSink.Instance, weenie, geometry, new DatAnimationSource(dats), id: bodyId);
                world.UseTime(0.0);
                var start = new CellFrame(cell, RetailFrames.SetHeading(new AcFrame(at, Quaternion.Identity), heading));
                var oursPlaced = walker.Place(start);

                Crash.Doing = $"making the client's body for {name} sample {sample} (0x{block:X4})";
                var body = (byte*)((delegate* unmanaged[Cdecl]<uint, uint, int, nint>)image.At(MakeObjectByData))(HumanSetup, bodyId, 1);
                *(byte**)(body + ObjWeenie) = stubWeenie;
                Assert(((delegate* unmanaged[Thiscall]<byte*, uint, int>)image.At(SetMotionTableId))(body, OfflineWalker.HumanMotionTableId) != 0, "the client's body takes the human motion table");
                ViewFrom(image, block, cell);
                var p = NewPosition(image, cell, start.Frame.Origin, start.Frame.Orientation);
                var theirsPlaced = ((delegate* unmanaged[Thiscall]<byte*, byte*, int>)image.At(EnterWorld))(body, p) != 0;
                NativeMemory.Free(p);
                *(double*)image.At(PhysicsCurrentTime) = 0.0;
                *(double*)(body + ObjUpdateTime) = 0.0;
                var placedSame = oursPlaced == theirsPlaced && walker.Position == ClientPosition(body);
                tally.Add(placedSame, () => $"sample {sample} heading {heading:R}: placed retail {theirsPlaced} {Describe(ClientPosition(body))} ours {oursPlaced} {Describe(walker.Position)}");
                if (!placedSame)
                {
                    LeaveClientWorld(image, body);
                    walker.Physics.LeaveWorld();
                    continue;
                }

                SceneTarget? standing = null;
                if (target is { } where)
                {
                    standing = PlaceTarget(image, tally, world, human!, block, sample, start, heading, where);
                    if (standing is null)
                    {
                        LeaveClientWorld(image, body);
                        walker.Physics.LeaveWorld();
                        continue;
                    }

                    AddToClientObjects(image, maint, body);
                    AddToClientObjects(image, maint, standing.Theirs);
                }

                foreach (var command in script.Where(c => c.Frame == 0))
                {
                    Apply(image, tally, walker, body, command, sample, start, heading, runRate, standing);
                }

                var now = 0.0;
                for (var frame = 1; frame <= frames; frame++)
                {
                    now += 1.0 / 60.0;
                    foreach (var command in script.Where(c => c.Frame == frame))
                    {
                        Apply(image, tally, walker, body, command, sample, start, heading, runRate, standing);
                    }

                    var traced = o.Trace != 0 && frame == o.Trace;
                    if (traced)
                    {
                        _traceBlock = block;
                        Console.WriteLine($"trace frame {frame}: ours from {Describe(walker.Position)}, retail from {Describe(ClientPosition(body))}");
                        TransitionTrace.Sink = Console.WriteLine;
                    }

                    var ran = walker.Tick(now);
                    TransitionTrace.Sink = null;
                    *(double*)image.At(PhysicsCurrentTime) = now;
                    if (ran)
                    {
                        Crash.Doing = $"the client's update_object for {name} sample {sample} frame {frame}";
                        Hooks.Enabled = traced || o.Trace == 0xFFFF;
                        if (o.Trace == 0xFFFF)
                        {
                            Console.WriteLine($"update frame {frame}");
                        }

                        ((delegate* unmanaged[Thiscall]<byte*, void>)image.At(UpdateObject))(body);
                        Hooks.Enabled = false;
                        ViewFrom(image, block, ClientPosition(body).CellId);
                    }

                    var ours = walker.Position;
                    var theirs = ClientPosition(body);
                    if (o.Trace == 0xFFFF)
                    {
                        // CPhysicsObj: velocity +0xE0, movement manager +0xC4, whose +0x4 is the MoveToManager (previous distance +0x10C, its
                        // time +0x110, moving away +0x144: CheckProgressMade 0x00529D00; GetCurrentDistance 0x00529DC0).
                        Console.WriteLine($"frame {frame} ran {ran}: retail {Describe(theirs)} v {*(Vector3*)(body + 0xE0):R} ours {Describe(ours)} v {walker.Physics.Velocity:R}{(walker.Physics.Movement?.MoveTo is { } m ? $" moveto cmd 0x{m.CurrentCommand:X8} aux 0x{m.AuxCommand:X8} prevdist {m.PreviousDistance:R} away {m.MovingAway} fails {m.FailProgressCount} cancels {m.Cancels} {m.LastCancelReason} moving {m.IsMovingTo} fwd 0x{walker.Physics.Movement.Motion.Interpreted.ForwardCommand:X8} speed {walker.Physics.Movement.Motion.Interpreted.ForwardSpeed:R}" : "")}");
                        var managerOfMoves = *(nint*)(body + 0xC4);
                        var clientMoveTo = managerOfMoves == 0 ? 0 : *(nint*)(managerOfMoves + 4);
                        if (clientMoveTo != 0)
                        {
                            Console.WriteLine($"  transient retail 0x{*(uint*)(body + ObjTransient):X} ours 0x{(uint)walker.Physics.TransientState:X}; retail moveto dist {((delegate* unmanaged[Thiscall]<nint, float>)image.At(0x00529DC0))(clientMoveTo):R} prevdist {*(float*)(clientMoveTo + 0x10C):R} prevtime {*(double*)(clientMoveTo + 0x110):R} away {*(int*)(clientMoveTo + 0x144)} node {(*(nint*)(clientMoveTo + 0x14C) == 0 ? float.NaN : *(float*)(*(nint*)(clientMoveTo + 0x14C) + 0xC)):R}; ours node {(walker.Physics.Movement?.MoveTo is { PendingActions.Count: > 0 } mm ? mm.PendingActions[0].Heading : float.NaN):R} dist {walker.Physics.Movement?.MoveTo?.GetCurrentDistance():R} prevtime {walker.Physics.Movement?.MoveTo?.PreviousDistanceTime:R}");
                        }
                    }

                    var at2 = frame;
                    tally.Add(ours == theirs, () => $"sample {sample} heading {heading:R} frame {at2}: retail {Describe(theirs)} ours {Describe(ours)}");
                    if (ours != theirs)
                    {
                        break;
                    }
                }

                Console.WriteLine($"sample {sample} (0x{block:X4} heading {heading:F1}): retail moved {start.GetOffset(ClientPosition(body)).Length():F3} m, ours {start.GetOffset(walker.Position).Length():F3} m in {frames / 60.0:F1} s");
                if (standing is not null)
                {
                    RemoveFromClientObjects(maint, body);
                    RemoveFromClientObjects(maint, standing.Theirs);
                    LeaveClientWorld(image, standing.Theirs);
                    standing.Ours.LeaveWorld();
                }

                LeaveClientWorld(image, body);
                walker.Physics.LeaveWorld();
            }
        }

        return tally.Report();
    }

    /// <summary>
    /// Stands a person (a human body with no weenie and no motion table, facing north) where <paramref name="where"/> says, in both worlds, each
    /// placed by its own enter_world, and compares the two placements; null when either world could not place it there (a wall, a tree).
    /// </summary>
    private static SceneTarget? PlaceTarget(
        RetailImage image, Tally tally, PhysicsWorld world, PhysicsSetup human, uint block, int sample, in CellFrame start, float heading, TargetSpec where)
    {
        var toward = (heading + where.Bearing) * MathF.PI / 180f;
        var cell = start.CellId;
        var local = start.Frame.Origin + (where.Distance * new Vector3(MathF.Sin(toward), MathF.Cos(toward), 0f));
        if (!LandDefs.AdjustToOutside(ref cell, ref local))
        {
            return null;
        }

        var id = 0x50008000u + (uint)sample;
        var ours = new PhysicsObj(world, human, id);
        var at = new CellFrame(cell, new AcFrame(local, Quaternion.Identity));
        var oursPlaced = ours.EnterWorld(at, slide: true);
        Crash.Doing = $"placing the client's target for sample {sample}";
        var theirs = (byte*)((delegate* unmanaged[Cdecl]<uint, uint, int, nint>)image.At(MakeObjectByData))(HumanSetup, id, 1);
        var p = NewPosition(image, cell, local, Quaternion.Identity);
        var theirsPlaced = ((delegate* unmanaged[Thiscall]<byte*, byte*, int>)image.At(EnterWorld))(theirs, p) != 0;
        NativeMemory.Free(p);
        ViewFrom(image, block, start.CellId);
        var same = oursPlaced == theirsPlaced && (!oursPlaced || ours.Position == ClientPosition(theirs));
        tally.Add(same, () => $"sample {sample}: the target placed retail {theirsPlaced} {Describe(ClientPosition(theirs))} ours {oursPlaced} {Describe(ours.Position)}");
        if (same && oursPlaced)
        {
            return new SceneTarget(id, ours, (nint)theirs);
        }

        if (theirsPlaced)
        {
            LeaveClientWorld(image, theirs);
        }

        ours.LeaveWorld();
        return null;
    }
}

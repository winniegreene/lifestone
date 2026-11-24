using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement;
using Lifestone.Data.Animation;
using Lifestone.Data.Magic;
using Lifestone.Data.Motion;
using Lifestone.Data.Physics;
using Lifestone.Client.Avatars;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.Objects;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.World;

namespace Lifestone.RetailOracle;

/// <summary>
/// The cast scenes (docs/retail-oracle.md, "Motion"): the player's body on each side takes ACE's cast as the server sends it, and the two
/// animation sequences are compared frame by frame. ACE's sequence (<c>Player.CreatePlayerSpell</c>, non-PK): the Magic stance, one wind-up per
/// scarab and the talisman's gesture at <see cref="CastGesturePlanner.CastSpeed"/> with turn speed 2.25 (<c>EnqueueMotionMagic</c>), each after the
/// last one's <c>GetAnimationLength</c>; then the spell's effects and, in the same tick, Ready at speed 1 (<c>FinishCast</c>).
/// </summary>
internal static unsafe partial class Program
{
    private static readonly (string Name, Func<RetailImage, Options, int> Run)[] CastVerbs =
    [
        ("cast-flame-bolt", (i, o) => CastScene(i, o, "cast-flame-bolt", 85)),
        ("cast-portal-recall", (i, o) => CastScene(i, o, "cast-portal-recall", 2645)),
        ("cast-heal-self", (i, o) => CastScene(i, o, "cast-heal-self", 1157)),
        ("cast-strength-self", (i, o) => CastScene(i, o, "cast-strength-self", 2)),

        // Back to back, as the autopilot casts (its next cast goes out within 10 ms of ACE's use-done, 1.0 s after the effect: run16 logs,
        // e.g. 18:11:19.693 and 18:11:22.976), and a cast sent 2 frames after the change to the Magic stance (run17 18:850 then 18:882).
        ("cast-heal-self-x4", (i, o) => CastScene(i, o, "cast-heal-self-x4", 1157, casts: 4)),
        ("cast-flame-bolt-x4", (i, o) => CastScene(i, o, "cast-flame-bolt-x4", 85, casts: 4)),
        ("cast-other-buff-x4", (i, o) => CastScene(i, o, "cast-other-buff-x4", 2108, casts: 4)),
        ("cast-after-stance", (i, o) => CastScene(i, o, "cast-after-stance", 85, start: 2)),

        // The same with the automation's wait for her hands (CastTracker.WaitReason): each spell lands where a single cast's does.
        ("cast-heal-self-x4-wait", (i, o) => CastScene(i, o, "cast-heal-self-x4-wait", 1157, casts: 4, waitForHands: true)),
        ("cast-flame-bolt-x4-wait", (i, o) => CastScene(i, o, "cast-flame-bolt-x4-wait", 85, casts: 4, waitForHands: true)),
        ("cast-other-buff-x4-wait", (i, o) => CastScene(i, o, "cast-other-buff-x4-wait", 2108, casts: 4, waitForHands: true)),
        ("cast-after-stance-wait", (i, o) => CastScene(i, o, "cast-after-stance-wait", 85, casts: 2, start: 2, waitForHands: true)),
    ];

    // The client's layouts (11.6096), read from its code: CPhysicsObj::UpdatePartsInternal (0x00510140) hands CPartArray::Update the part array
    // at CPhysicsObj+0x10; CPartArray::Update (0x005188E0) updates the CSequence at +0x8; CSequence::update (0x00526780) hands update_internal
    // &curr_anim (+0x38) and &frame_number (+0x30, a double). AnimSequenceNode (constructor 0x00526930, get_starting_frame 0x00526880,
    // set_animation_id 0x00526960): the CAnimation at +0xC, framerate +0x10, low frame +0x14, high frame +0x18; CAnimation's frame count +0x48.
    private const int ObjPartArray = 0x10, PartArraySequence = 0x8, SequenceFrameNumber = 0x30, SequenceCurrentAnim = 0x38;
    private const int NodeAnim = 0xC, NodeFramerate = 0x10, NodeLowFrame = 0x14, NodeHighFrame = 0x18, AnimNumFrames = 0x48;

    /// <summary>ACE <c>EnqueueMotionMagic</c>'s turn speed (<c>motion.MotionState.TurnSpeed = 2.25f</c>).</summary>
    private const float AceMagicTurnSpeed = 2.25f;

    /// <summary>One sequence's state: the playing node's framerate, frames and animation length, and the frame number.</summary>
    private readonly record struct SequenceState(float Framerate, int Low, int High, int NumFrames, double Frame)
    {
        public string Node => string.Create(CultureInfo.InvariantCulture, $"[{Low}..{High} of {NumFrames}] @{Framerate:R}");

        public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Node} frame {Frame:F4}");
    }

    private static SequenceState RetailSequence(byte* body)
    {
        var parts = *(byte**)(body + ObjPartArray);
        var sequence = parts + PartArraySequence;
        var node = *(byte**)(sequence + SequenceCurrentAnim);
        var frame = *(double*)(sequence + SequenceFrameNumber);
        if (node == null)
        {
            return new SequenceState(0f, 0, 0, 0, frame);
        }

        var anim = *(byte**)(node + NodeAnim);
        return new SequenceState(*(float*)(node + NodeFramerate), *(int*)(node + NodeLowFrame), *(int*)(node + NodeHighFrame), anim == null ? 0 : *(int*)(anim + AnimNumFrames), frame);
    }

    private static SequenceState OurSequence(MotionPlayer player)
    {
        var node = player.Sequence.CurrentNode?.Value;
        return node is null
            ? new SequenceState(0f, 0, 0, 0, player.Sequence.FrameNumber)
            : new SequenceState(node.Framerate, node.LowFrame, node.HighFrame, node.Anim?.NumFrames ?? 0, player.Sequence.FrameNumber);
    }

    /// <summary>A server UpdateMotion of the cast, at <paramref name="Frame"/>; <paramref name="Effect"/> marks the one sent with the spell's effects.</summary>
    private readonly record struct CastMessage(int Frame, uint Forward, float Speed, float TurnSpeed, string What, bool Effect = false);

    /// <summary>
    /// The body of a type-0 MovementData as ACE writes it (MovementData.Write, InterpretedMotionState.Write; BuildMovementFlags sets a field's
    /// flag only when it is not its default): u8 type 0, u8 flags 0, u16 stance; u32 flags | 0 commands &lt;&lt; 7; the style and forward low
    /// words; the forward and turn speeds when not 1. The state is 4-aligned here, so no pad.
    /// </summary>
    private static byte[] InterpretedBytes(ushort stance, ushort style, ushort forward, float speed, float turnSpeed)
    {
        uint flags = 0x1 | 0x2;
        if (speed != 1f)
        {
            flags |= 0x4;
        }

        if (turnSpeed != 1f)
        {
            flags |= 0x40;
        }

        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write((byte)WireMovementType.InterpretedMotion);
        writer.Write((byte)0);
        writer.Write(stance);
        writer.Write(flags);
        writer.Write(style);
        writer.Write(forward);
        if (speed != 1f)
        {
            writer.Write(speed);
        }

        if (turnSpeed != 1f)
        {
            writer.Write(turnSpeed);
        }

        Assert(stream.Length % 4 == 0, "the interpreted state is 4-aligned");
        writer.Flush();
        return stream.ToArray();
    }

    /// <summary>
    /// Where a lone cast from rest lands on our sequence, in the scenes' order of a frame (the messages, then the step): the mirror alone, which
    /// plays what her body plays (the scenes' per-frame check).
    /// </summary>
    private static SequenceState LoneCastEffect(MotionTableData table, IAnimationSource animations, CastPlan plan)
    {
        var magic = MotionCommandTable.ToWire(MotionCommands.Magic);
        WireMovement Move(uint forward, float speed, float turnSpeed) => WireMovement.Interpreted(
            magic, new WireInterpretedMotion(magic, MotionCommandTable.ToWire(forward), null, null, speed == 1f ? null : speed, null, turnSpeed == 1f ? null : turnSpeed));
        var mirror = new SelfMotionMirror(table, animations, 0.0);
        mirror.Apply(Move(MotionCommands.Ready, 1f, 1f), [], autonomous: false);
        mirror.Settle();
        var now = 0.0;
        for (var frame = 1; ; frame++)
        {
            now += 1.0 / 60.0;
            var effect = false;
            foreach (var step in plan.Steps.Where(s => 1 + (int)Math.Round(s.StartTime * 60.0) == frame))
            {
                switch (step.Kind)
                {
                    case CastStepKind.Windup:
                    case CastStepKind.CastGesture:
                        mirror.Apply(Move(step.Motion, step.Speed, AceMagicTurnSpeed), [], autonomous: false);
                        break;
                    case CastStepKind.ReturnToReady:
                        mirror.Apply(Move(MotionCommands.Ready, 1f, 1f), [], autonomous: false);
                        effect = true;
                        break;
                }
            }

            mirror.AdvanceTo(now);
            if (effect)
            {
                return OurSequence(mirror.Parts);
            }
        }
    }

    private static int CastScene(RetailImage image, Options o, string name, uint spellId, int casts = 1, int start = 60, bool waitForHands = false)
    {
        var tally = new Tally(name);
        var dats = ClientWorld.Dats;
        var animations = new DatAnimationSource(dats);
        var table = animations.GetMotionTable(OfflineWalker.HumanMotionTableId)!;
        var spells = SpellTableData.Load(dats);
        var plan = CastGesturePlanner.Plan(spells.Spells[spellId], SpellComponentTableData.Load(dats), table, animations);
        // ACE's messages for one cast sent at frame `at`. Each cast after the first may start once ACE's FinishCast frees her, RecoilSeconds after
        // the last effect; with waitForHands it also waits, as the automation does, until her mirrored sequence has no link left
        // (CastTracker.WaitReason, SelfMotionMirror).
        var recoilFrames = (int)Math.Round(CastGesturePlanner.RecoilSeconds * 60.0);
        var messages = new List<CastMessage>();
        void PlanCast(int at)
        {
            foreach (var step in plan.Steps)
            {
                var frame = at + (int)Math.Round(step.StartTime * 60.0);
                switch (step.Kind)
                {
                    case CastStepKind.Windup:
                    case CastStepKind.CastGesture:
                        messages.Add(new CastMessage(frame, step.Motion, step.Speed, AceMagicTurnSpeed, $"{step.Kind} {MotionCommands.Name(step.Motion)} x{step.Speed}"));
                        break;
                    case CastStepKind.ReturnToReady:
                        messages.Add(new CastMessage(frame, MotionCommands.Ready, 1f, 1f, "the spell's effects and Ready x1", Effect: true));
                        break;
                }
            }

            Console.WriteLine($"  frame {at}: cast {messages.Count(m => m.Effect)} of {casts} goes out");
        }

        Console.WriteLine($"{name}: spell {spellId} {plan.Spell.Name}; ACE's messages at 60 a second, the first cast at frame {start}{(waitForHands ? ", each cast once her hands are free" : string.Empty)}");

        var geometry = new PhysicsGeometryLibrary(dats);
        var builder = new LandblockCollisionBuilder(dats, geometry);
        var weenie = new OfflinePlayerWeenie(OfflinePlayerWeenie.PlaceholderRunSkill);
        Assert(weenie.TryGetRunRate(out var runRate), "the walker's weenie has a run rate");
        var stubWeenie = StubWeenie(weenie, runRate);
        var repo = Path.GetDirectoryName(Path.GetDirectoryName(o.Client))!;
        var line = File.ReadLines(Path.Combine(repo, "cache", "world-walk", "sw2-moves", "results.jsonl")).First();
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
        var move = doc.RootElement.GetProperty("moves").EnumerateArray()
            .First(m => (m.GetProperty("cell").GetUInt32() & 0xFFFF) < 0x100 && m.GetProperty("kind").GetString() is "slope" or "landblock-edge");
        var cell = move.GetProperty("cell").GetUInt32();
        var at = new Vector3(move.GetProperty("x").GetSingle(), move.GetProperty("y").GetSingle(), move.GetProperty("z").GetSingle());
        const uint bodyId = 0x50000101u;
        var player = new MotionPlayer(table, animations);
        var walker = OfflineWalker.Create(dats, world, NullLogSink.Instance, weenie, geometry, animations, parts: player, id: bodyId);
        var hands = new SelfMotionMirror(table, animations, 0.0);
        world.UseTime(0.0);
        var startAt = new CellFrame(cell, new AcFrame(at, Quaternion.Identity));
        var oursPlaced = walker.Place(startAt);
        var body = (byte*)((delegate* unmanaged[Cdecl]<uint, uint, int, nint>)image.At(MakeObjectByData))(HumanSetup, bodyId, 1);
        *(byte**)(body + ObjWeenie) = stubWeenie;
        Assert(((delegate* unmanaged[Thiscall]<byte*, uint, int>)image.At(SetMotionTableId))(body, OfflineWalker.HumanMotionTableId) != 0, "the client's body takes the human motion table");
        ViewFrom(image, block, cell);
        var p = NewPosition(image, cell, startAt.Frame.Origin, startAt.Frame.Orientation);
        var theirsPlaced = ((delegate* unmanaged[Thiscall]<byte*, byte*, int>)image.At(EnterWorld))(body, p) != 0;
        NativeMemory.Free(p);
        *(double*)image.At(PhysicsCurrentTime) = 0.0;
        *(double*)(body + ObjUpdateTime) = 0.0;
        tally.Add(oursPlaced && theirsPlaced && walker.Position == ClientPosition(body), () => $"placed retail {theirsPlaced} ours {oursPlaced}");

        var magic = MotionCommandTable.ToWire(MotionCommands.Magic);
        var ready = MotionCommandTable.ToWire(MotionCommands.Ready);
        var now = 0.0;
        void Send(ushort forward, float speed, float turnSpeed, string what)
        {
            var movement = WireMovement.Interpreted(magic, new WireInterpretedMotion(magic, forward, null, null, speed == 1f ? null : speed, null, turnSpeed == 1f ? null : turnSpeed));
            var applied = ((IPlayerMovementBody)walker.Body).ApplyServerMovement(movement, [], autonomous: false, out _);
            tally.Add(applied == MovementUnpackResult.Applied, () => $"our {what} answered {applied}");
            tally.Add(hands.Apply(movement, [], autonomous: false), () => $"the mirror refused {what}");
            UnpackOnClient(image, tally, body, InterpretedBytes(magic, magic, forward, speed, turnSpeed), 1, what);
        }

        // ACE's combat-mode change to Magic: the stance with Ready.
        Send(ready, 1f, 1f, "the Magic stance");
        string? lastRetail = null, lastOurs = null;
        var differences = 0;
        var castsOut = 0;
        var lastEffect = int.MinValue / 2;
        var effects = new List<SequenceState>();
        if (start <= 1)
        {
            PlanCast(1);
            castsOut++;
        }

        for (var frame = 1; castsOut < casts || messages.Any(m => m.Frame >= frame) || frame <= lastEffect + 90; frame++)
        {
            now += 1.0 / 60.0;
            var effectNow = false;
            foreach (var m in messages.Where(m => m.Frame == frame))
            {
                Send(MotionCommandTable.ToWire(m.Forward), m.Speed, m.TurnSpeed, m.What);
                Console.WriteLine($"  frame {frame}: the server sends {m.What}");
                if (m.Effect)
                {
                    effectNow = true;
                    lastEffect = frame;
                }
            }

            var ran = walker.Tick(now);
            *(double*)image.At(PhysicsCurrentTime) = now;
            if (ran)
            {
                Crash.Doing = $"the client's update_object for {name} frame {frame}";
                ((delegate* unmanaged[Thiscall]<byte*, void>)image.At(UpdateObject))(body);
                ViewFrom(image, block, ClientPosition(body).CellId);
            }

            var theirs = RetailSequence(body);
            var ours = OurSequence(player);
            hands.AdvanceTo(now);
            var mirrored = OurSequence(hands.Parts);
            if (theirs.Node != lastRetail || ours.Node != lastOurs || effectNow)
            {
                Console.WriteLine($"  frame {frame} ({(frame - start) / 60.0:F3} s){(effectNow ? " EFFECT" : "")}: retail {theirs}; ours {ours}; links left {hands.LinksLeftSeconds:F3} s");
                lastRetail = theirs.Node;
                lastOurs = ours.Node;
            }

            if (effectNow)
            {
                effects.Add(theirs);
            }

            var same = theirs.Node == ours.Node && Math.Abs(theirs.Frame - ours.Frame) < 1e-6;
            var at2 = frame;
            tally.Add(same, () => string.Create(CultureInfo.InvariantCulture, $"frame {at2}: retail {theirs.Node} {theirs.Frame:R} ours {ours.Node} {ours.Frame:R}"));

            // The mirror the automation waits on plays what her body plays.
            tally.Add(
                mirrored.Node == ours.Node && Math.Abs(mirrored.Frame - ours.Frame) < 1e-6,
                () => string.Create(CultureInfo.InvariantCulture, $"frame {at2}: the mirror {mirrored.Node} {mirrored.Frame:R}, her body {ours.Node} {ours.Frame:R}"));

            // The next cast, decided at the end of the frame as the Action API decides after its tick, reaches the server for the next frame.
            var free = castsOut == 0 ? frame + 1 >= start : messages.Count(m => m.Effect && m.Frame <= lastEffect) == castsOut && frame + 1 >= lastEffect + recoilFrames;
            if (castsOut < casts && free && (!waitForHands || hands.LinksLeftSeconds <= 0.0))
            {
                PlanCast(frame + 1);
                castsOut++;
            }
            if (!same && ++differences >= 5)
            {
                break;
            }
        }

        if (waitForHands)
        {
            // Waiting for her hands, every spell lands where a lone cast from rest does: on the same node of the raise, within two world steps of it.
            // PhysicsClock's 30 Hz gate moves both ends by up to a step: the frame her wind-up starts on, and the frame the effect is sampled on.
            var lone = LoneCastEffect(table, animations, plan);
            Console.WriteLine($"  a lone cast from rest lands at {lone}");
            for (var i = 0; i < effects.Count; i++)
            {
                var e = effects[i];
                var n = i + 1;
                tally.Add(e.Node == lone.Node && Math.Abs(e.Frame - lone.Frame) <= (2 * Math.Abs(lone.Framerate) * PhysicsGlobals.MinQuantum) + 1e-6, () => string.Create(CultureInfo.InvariantCulture, $"spell {n} lands at {e}, a lone cast at {lone}"));
            }
        }

        LeaveClientWorld(image, body);
        walker.Physics.LeaveWorld();
        return tally.Report();
    }
}

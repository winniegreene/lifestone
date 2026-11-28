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
    /// <summary>The live run's self chain (one-window.log 22:14:30.612 to 22:14:41.846).</summary>
    private static readonly uint[] LiveChain = [1158, 1158, 1677, 1178, 1178, 82];

    /// <summary>The spells she casts at level 13 (the live run's casts, one-window.log), each alone from rest.</summary>
    private static readonly uint[] LiveSpells = [1158, 1677, 1178, 82, 143, 1237, 1249];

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
        ("cast-heal-self-x4-wait", (i, o) => CastScene(i, o, "cast-heal-self-x4-wait", 1157, casts: 4, wait: CastWait.Hands)),
        ("cast-flame-bolt-x4-wait", (i, o) => CastScene(i, o, "cast-flame-bolt-x4-wait", 85, casts: 4, wait: CastWait.Hands)),
        ("cast-other-buff-x4-wait", (i, o) => CastScene(i, o, "cast-other-buff-x4-wait", 2108, casts: 4, wait: CastWait.Hands)),
        ("cast-after-stance-wait", (i, o) => CastScene(i, o, "cast-after-stance-wait", 85, casts: 2, start: 2, wait: CastWait.Hands)),

        // The spells she casts at level 13, each alone from rest: Heal Self III, Stamina to Mana Self II, Revitalize Self II, Flame Bolt III,
        // Flame Volley III, Drain Health Other I and Drain Stamina Other I.
        ("cast-live-spells", (i, o) => LiveSpellScenes(i, o)),

        // The live run's self chain (one-window.log 22:14:30.612 to 22:14:41.846: Heal Self III twice, Stamina to Mana Self II, Revitalize Self II
        // twice, Flame Bolt III), each sent the frame ACE frees her, and with the wait.
        ("cast-live-chain", (i, o) => CastScene(i, o, "cast-live-chain", LiveChain, LiveChain.Length, 60, CastWait.None, CastLead.None)),
        ("cast-live-chain-wait", (i, o) => CastScene(i, o, "cast-live-chain-wait", LiveChain, LiveChain.Length, 60, CastWait.Hands, CastLead.None)),

        // The same chain after the walk the live chain followed: her own walk in the Magic stance, stopped 7 frames before the first cast; on the
        // mirror's links alone, and with the wait.
        ("cast-live-chain-after-walk-links-wait", (i, o) => CastScene(i, o, "cast-live-chain-after-walk-links-wait", LiveChain, LiveChain.Length, 120, CastWait.Links, CastLead.WalkStop)),
        ("cast-live-chain-after-walk-wait", (i, o) => CastScene(i, o, "cast-live-chain-after-walk-wait", LiveChain, LiveChain.Length, 120, CastWait.Hands, CastLead.WalkStop)),

        // Four Flame Bolt III, each at the other of two people 80 degrees apart, so ACE turns her before each one; on the mirror's links alone, and
        // with the wait.
        ("cast-flame-bolt-turns-links-wait", (i, o) => CastScene(i, o, "cast-flame-bolt-turns-links-wait", [82], 4, 60, CastWait.Links, CastLead.TurnTo)),
        ("cast-flame-bolt-turns-wait", (i, o) => CastScene(i, o, "cast-flame-bolt-turns-wait", [82], 4, 60, CastWait.Hands, CastLead.TurnTo)),

        // Bludgeon Bane IV, a buff the live run retried at a fizzle: the first two fizzle and the client asks again at each fizzle, before ACE's
        // Ready for it has come (one-window.log 22:02:44.675 and 22:35:22.565: the retry asked within 7 ms, no wait logged); ACE queues the retry
        // and starts it at the recoil's end. On the mirror's links alone, and with the wait.
        ("cast-fizzle-retries-links-wait", (i, o) => CastScene(i, o, "cast-fizzle-retries-links-wait", [1514], 4, 60, CastWait.Links, CastLead.None, fizzles: 2)),
        ("cast-fizzle-retries-wait", (i, o) => CastScene(i, o, "cast-fizzle-retries-wait", [1514], 4, 60, CastWait.Hands, CastLead.None, fizzles: 2)),
    ];

    private static int LiveSpellScenes(RetailImage image, Options o)
    {
        var worst = 0;
        foreach (var id in LiveSpells)
        {
            worst = Math.Max(worst, CastScene(image, o, "cast-live-spell-" + id, [id], 1, 60, CastWait.None, CastLead.None));
        }

        return worst;
    }

    // The client's layouts (11.6096), read from its code: CPhysicsObj::UpdatePartsInternal (0x00510140) hands CPartArray::Update the part array
    // at CPhysicsObj+0x10; CPartArray::Update (0x005188E0) updates the CSequence at +0x8; CSequence::update (0x00526780) hands update_internal
    // &curr_anim (+0x38) and &frame_number (+0x30, a double). AnimSequenceNode (constructor 0x00526930, get_starting_frame 0x00526880,
    // set_animation_id 0x00526960): the CAnimation at +0xC, framerate +0x10, low frame +0x14, high frame +0x18; CAnimation's frame count +0x48.
    private const int ObjPartArray = 0x10, PartArraySequence = 0x8, SequenceFrameNumber = 0x30, SequenceCurrentAnim = 0x38;
    private const int NodeAnim = 0xC, NodeFramerate = 0x10, NodeLowFrame = 0x14, NodeHighFrame = 0x18, AnimNumFrames = 0x48;

    /// <summary>
    /// <c>CPhysicsObj::last_move_was_autonomous</c>, which <c>CPhysics::SetObjectMovement</c> (0x0050A160) sets from a server movement's autonomous
    /// bit before <c>unpack_movement</c>: the scenes call <c>unpack_movement</c> directly, so they set it themselves. The offset is the one
    /// <c>CPhysicsObj::movement_is_autonomous</c> (0x0050F600) reads.
    /// </summary>
    private const int ObjLastMoveWasAutonomous = 0xCC;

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

    /// <summary>
    /// A server UpdateMotion of the cast, at <paramref name="Frame"/>; <paramref name="Effect"/> marks the one sent with the spell's effects. With
    /// <paramref name="TurnTo"/> at 0 or above it is ACE's TurnToObject to the scene's person of that index instead (<c>Creature.Rotate</c>).
    /// </summary>
    private readonly record struct CastMessage(int Frame, uint Forward, float Speed, float TurnSpeed, string What, bool Effect = false, int TurnTo = -1);

    /// <summary>What a scene's next cast waits for, besides ACE freeing her.</summary>
    private enum CastWait
    {
        /// <summary>Nothing: the cast goes the frame ACE frees her.</summary>
        None,

        /// <summary>The mirror's links alone (<see cref="SelfMotionMirror.LinksLeftSeconds"/>), without her last cast's Ready.</summary>
        Links,

        /// <summary>
        /// As <c>CastTracker.WaitReason</c> waits: until her body's own links are played (<see cref="SelfMotionMirror.LinksLeft"/> on her body's sequence)
        /// and the server's Ready for her last cast has come (<see cref="SelfMotionMirror.AwaitsReady"/>).
        /// </summary>
        Hands,
    }

    /// <summary>What her body does in a cast scene besides ACE's cast messages.</summary>
    private enum CastLead
    {
        None,

        /// <summary>
        /// She walks forward in the Magic stance and stops <see cref="WalkStopLeadFrames"/> before the first cast: her client plays both on her body
        /// (<c>CPhysicsObj::DoMotion</c>, <c>StopMotion</c>), and the server's echo of them is autonomous, which her body and the mirror ignore.
        /// </summary>
        WalkStop,

        /// <summary>
        /// Each cast is at one of two people standing apart, in turn: ACE's TurnToObject goes out with the request and the cast's gestures follow
        /// its rotate delay (<c>HandleActionCastTargetedSpell</c>, non-PK, and <c>Creature.Rotate</c>).
        /// </summary>
        TurnTo,
    }

    /// <summary>
    /// The walk-stop scene's stop, in frames before the first cast: 7 frames, as the live run's own stop went out 118 ms before its cast
    /// (one-window.log 22:14:30.494, the MoveIntent stop of WalkForward, and 22:14:30.612, the Heal Self III).
    /// </summary>
    private const int WalkStopLeadFrames = 7;

    /// <summary>
    /// A fizzle's Ready reaches her client this many frames after the fizzle's WeenieError: the order the live retries show (the WeenieError first,
    /// the retry asked before the Ready was played: one-window.log 22:02:44.675 and 22:35:22.565, no wait logged), one frame as the least gap.
    /// </summary>
    private const int FizzleReadyLagFrames = 1;

    /// <summary>The turn scene's two people: 6 m from her start, 40 degrees each side of her facing.</summary>
    private const float TurnTargetDistance = 6f, TurnTargetBearing = 40f;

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
    /// Where a lone cast from rest lands on our sequence, and the links it then has left, in the scenes' order of a frame (the messages, then the
    /// step): the mirror alone, which plays what her body plays (the scenes' per-frame check).
    /// </summary>
    private static (SequenceState State, double LinksLeft) LoneCastEffect(MotionTableData table, IAnimationSource animations, CastPlan plan)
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
                return (OurSequence(mirror.Parts), mirror.LinksLeftSeconds);
            }
        }
    }

    private static int CastScene(RetailImage image, Options o, string name, uint spellId, int casts = 1, int start = 60, CastWait wait = CastWait.None) =>
        CastScene(image, o, name, [spellId], casts, start, wait, CastLead.None);

    /// <summary>
    /// <paramref name="casts"/> casts of <paramref name="chain"/>'s spells in turn, the first sent at frame <paramref name="start"/>, after
    /// <paramref name="lead"/>; the first <paramref name="fizzles"/> fizzle. Every effect is printed beside where a lone cast of its spell from rest
    /// lands; with <see cref="CastWait.Hands"/> each must land there.
    /// </summary>
    private static int CastScene(RetailImage image, Options o, string name, uint[] chain, int casts, int start, CastWait wait, CastLead lead, int fizzles = 0)
    {
        var tally = new Tally(name);
        var dats = ClientWorld.Dats;
        var animations = new DatAnimationSource(dats);
        var table = animations.GetMotionTable(OfflineWalker.HumanMotionTableId)!;
        var spells = SpellTableData.Load(dats);
        var components = SpellComponentTableData.Load(dats);
        var plans = chain.Select(id => CastGesturePlanner.Plan(spells.Spells[id], components, table, animations)).ToArray();
        CastPlan PlanOf(int cast) => plans[cast % plans.Length];

        // ACE's rotate delay for the turn scene (Creature.GetRotateDelay): the angle over the omega of the default style's TurnRight cycle
        // (Physics.Animation.MotionTable.GetTurnSpeed). The server's heading is the last person's direction (Creature.Rotate sets it after the delay).
        var turnSpeed = Math.Abs(table.Cycles[MotionTableData.Key(table.DefaultStyle, MotionCommands.TurnRight)].Omega.Z);
        double RotateDelay(int cast) => Math.PI / turnSpeed / 180.0 * (cast == 0 ? TurnTargetBearing : 2f * TurnTargetBearing);

        // ACE's messages for one cast sent at frame `at`. The client may ask the next cast once ACE's FinishCast frees her (its UseDone, RecoilSeconds
        // after the effect), or at once on a fizzle (the WeenieError ends the cast for the client; ACE's Ready follows it, FizzleReadyLagFrames later).
        // ACE starts a cast asked while it is still busy at the recoil's end (spellcast_recoil_queue: HandleCastQueue in FinishCast). Waiting, the
        // client also holds the cast as CastWait says.
        var recoilFrames = (int)Math.Round(CastGesturePlanner.RecoilSeconds * 60.0);
        var messages = new List<CastMessage>();
        var sent = 0;
        var clientFree = start;
        var serverFree = int.MinValue;
        void PlanCast(int at)
        {
            var plan = PlanOf(sent);
            at = Math.Max(at, serverFree);
            var gestures = at;
            if (lead == CastLead.TurnTo)
            {
                messages.Add(new CastMessage(at, 0, 0f, 0f, $"TurnToObject to person {sent % 2}", TurnTo: sent % 2));
                gestures = at + (int)Math.Round(RotateDelay(sent) * 60.0);
            }

            foreach (var step in plan.Steps)
            {
                var frame = gestures + (int)Math.Round(step.StartTime * 60.0);
                switch (step.Kind)
                {
                    case CastStepKind.Windup:
                    case CastStepKind.CastGesture:
                        messages.Add(new CastMessage(frame, step.Motion, step.Speed, AceMagicTurnSpeed, $"{step.Kind} {MotionCommands.Name(step.Motion)} x{step.Speed}"));
                        break;
                    case CastStepKind.ReturnToReady when sent < fizzles:
                        messages.Add(new CastMessage(frame + FizzleReadyLagFrames, MotionCommands.Ready, 1f, 1f, "Ready x1 after the fizzle"));
                        clientFree = frame;
                        serverFree = frame + recoilFrames;
                        break;
                    case CastStepKind.ReturnToReady:
                        messages.Add(new CastMessage(frame, MotionCommands.Ready, 1f, 1f, "the spell's effects and Ready x1", Effect: true));
                        clientFree = frame + recoilFrames;
                        serverFree = frame + recoilFrames;
                        break;
                }
            }

            sent++;
            Console.WriteLine($"  frame {at}: cast {sent} of {casts} ({plan.Spell.Name}) starts on the server{(sent <= fizzles ? "; it fizzles" : string.Empty)}");
        }

        Console.WriteLine($"{name}: {string.Join(", ", plans.Select(p => $"{p.Spell.Id} {p.Spell.Name}").Distinct())}; ACE's messages at 60 a second, the first cast at frame {start}{(wait == CastWait.None ? string.Empty : $", each cast once {(wait == CastWait.Hands ? "her hands are free" : "the mirror has no link left")}")}{(lead == CastLead.None ? string.Empty : $", after {lead}")}");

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

        // The turn scene's two people, in both worlds and in the client's object table, where its TurnToObject finds them.
        var people = new List<SceneTarget>();
        byte* maint = null;
        if (lead == CastLead.TurnTo)
        {
            var human = PhysicsSetup.Load(dats, OfflineWalker.HumanSetupId, geometry);
            Assert(human is not null, "the human Setup loads");
            maint = ClientObjectMaint(image);
            foreach (var bearing in new[] { TurnTargetBearing, -TurnTargetBearing })
            {
                var person = PlaceTarget(image, tally, world, human!, block, people.Count + 1, startAt, 0f, new TargetSpec(TurnTargetDistance, bearing));
                Assert(person is not null, $"a person stands {TurnTargetDistance} m away at {bearing} degrees");
                people.Add(person!);
            }

            AddToClientObjects(image, maint, body);
            foreach (var person in people)
            {
                AddToClientObjects(image, maint, person.Theirs);
            }
        }

        var magic = MotionCommandTable.ToWire(MotionCommands.Magic);
        var ready = MotionCommandTable.ToWire(MotionCommands.Ready);
        var now = 0.0;
        void Send(ushort forward, float speed, float turnSpeed, string what)
        {
            var movement = WireMovement.Interpreted(magic, new WireInterpretedMotion(magic, forward, null, null, speed == 1f ? null : speed, null, turnSpeed == 1f ? null : turnSpeed));
            var applied = ((IPlayerMovementBody)walker.Body).ApplyServerMovement(movement, [], autonomous: false, out _);
            tally.Add(applied == MovementUnpackResult.Applied, () => $"our {what} answered {applied}");
            tally.Add(hands.Apply(movement, [], autonomous: false), () => $"the mirror refused {what}");
            *(int*)(body + ObjLastMoveWasAutonomous) = 0;
            UnpackOnClient(image, tally, body, InterpretedBytes(magic, magic, forward, speed, turnSpeed), 1, what);
        }

        // ACE's TurnToObject in the Magic stance (Creature.TurnToObject: the default parameters; its DesiredHeading stays 0), as motion-turnto-object sends it.
        void SendTurnTo(SceneTarget person)
        {
            var turnTo = new WireTurnTo(person.Id, 0f, MovementParameters.FromTurnToWire((uint)MovementParameters.DefaultFlags, 1f, 0f));
            var movement = new WireMovement(WireMovementType.TurnToObject, magic, false, false, default, TurnTo: turnTo);
            var applied = ((IPlayerMovementBody)walker.Body).ApplyServerMovement(movement, [], autonomous: false, out _);
            tally.Add(applied == MovementUnpackResult.Applied, () => $"our TurnToObject answered {applied}");
            hands.Apply(movement, [], autonomous: false);
            *(int*)(body + ObjLastMoveWasAutonomous) = 0;
            UnpackOnClient(image, tally, body, TurnToBytes(magic, turnTo, toObject: true), 1, "TurnToObject");
        }

        // Her own walk, on both bodies (the client's DoMotion and StopMotion); the mirror is given the server's autonomous echo of it.
        void Walk(MotionStep step, int frame)
        {
            Apply(image, tally, walker, body, new MotionCommand(frame, step, MotionCommands.WalkForward), 1, startAt, 0f, runRate, null);
            var echo = WireMovement.Interpreted(magic, new WireInterpretedMotion(magic, step == MotionStep.Do ? MotionCommandTable.ToWire(MotionCommands.WalkForward) : ready, null, null, null, null, null));
            tally.Add(!hands.Apply(echo, [], autonomous: true), () => "the mirror played her autonomous echo");
            Console.WriteLine($"  frame {frame}: her client {(step == MotionStep.Do ? "starts" : "stops")} her walk");
        }

        // ACE's combat-mode change to Magic: the stance with Ready.
        Send(ready, 1f, 1f, "the Magic stance");
        string? lastRetail = null, lastOurs = null;
        var differences = 0;
        var mirrorDifferences = 0;
        var linksDifferences = 0;
        var castsOut = 0;
        var lastEffect = int.MinValue / 2;
        var effects = new List<(int Cast, SequenceState State, double BodyLeft)>();
        if (start <= 1)
        {
            PlanCast(1);
            castsOut++;
        }

        for (var frame = 1; castsOut < casts || messages.Any(m => m.Frame >= frame) || frame <= lastEffect + 90; frame++)
        {
            now += 1.0 / 60.0;
            if (lead == CastLead.WalkStop && frame == start - 60)
            {
                Walk(MotionStep.Do, frame);
            }
            else if (lead == CastLead.WalkStop && frame == start - WalkStopLeadFrames)
            {
                Walk(MotionStep.Stop, frame);
            }

            var effectNow = false;
            foreach (var m in messages.Where(m => m.Frame == frame))
            {
                if (m.TurnTo >= 0)
                {
                    SendTurnTo(people[m.TurnTo]);
                }
                else
                {
                    Send(MotionCommandTable.ToWire(m.Forward), m.Speed, m.TurnSpeed, m.What);
                }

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
            var bodyLeft = SelfMotionMirror.LinksLeft(player.Sequence);
            if (theirs.Node != lastRetail || ours.Node != lastOurs || effectNow)
            {
                Console.WriteLine($"  frame {frame} ({(frame - start) / 60.0:F3} s){(effectNow ? " EFFECT" : "")}: retail {theirs}; ours {ours}; links left: her body {bodyLeft:F3} s, the mirror {hands.LinksLeftSeconds:F3} s");
                lastRetail = theirs.Node;
                lastOurs = ours.Node;
            }

            if (effectNow)
            {
                effects.Add((fizzles + effects.Count, theirs, bodyLeft));
            }

            var same = theirs.Node == ours.Node && Math.Abs(theirs.Frame - ours.Frame) < 1e-6;
            var at2 = frame;
            tally.Add(same, () => string.Create(CultureInfo.InvariantCulture, $"frame {at2}: retail {theirs.Node} {theirs.Frame:R} ours {ours.Node} {ours.Frame:R}"));

            // Without a lead the mirror plays what her body plays, every frame. A lead plays motions the mirror never sees, so there its differences are
            // counted and printed.
            var mirrorSame = mirrored.Node == ours.Node && Math.Abs(mirrored.Frame - ours.Frame) < 1e-6;
            if (lead == CastLead.None)
            {
                tally.Add(mirrorSame, () => string.Create(CultureInfo.InvariantCulture, $"frame {at2}: the mirror {mirrored.Node} {mirrored.Frame:R}, her body {ours.Node} {ours.Frame:R}"));
            }
            else if (!mirrorSame)
            {
                mirrorDifferences++;
            }

            if (Math.Abs(bodyLeft - hands.LinksLeftSeconds) > 1e-6)
            {
                linksDifferences++;
            }

            // The next cast, decided at the end of the frame as the Action API decides after its tick, reaches the server for the next frame. Waiting, it
            // goes once her body's own sequence has no link left (ActionApi.HandsBusySeconds reads the body when the host has one).
            var free = frame + 1 >= clientFree;
            if (castsOut < casts && free && wait != CastWait.None && bodyLeft > 0.0 && hands.LinksLeftSeconds <= 0.0)
            {
                Console.WriteLine($"  frame {frame}: the mirror is at rest; her body still has {bodyLeft:F3} s of links");
            }

            var held = wait switch { CastWait.Hands => bodyLeft > 0.0 || hands.AwaitsReady, CastWait.Links => hands.LinksLeftSeconds > 0.0, _ => false };
            if (castsOut < casts && free && !held)
            {
                Console.WriteLine($"  frame {frame}: the client asks; links left: her body {bodyLeft:F3} s, the mirror {hands.LinksLeftSeconds:F3} s{(hands.AwaitsReady ? ", her last cast's Ready not yet come" : string.Empty)}");
                PlanCast(frame + 1);
                castsOut++;
            }

            if (!same && ++differences >= 5)
            {
                break;
            }
        }

        if (lead != CastLead.None)
        {
            Console.WriteLine($"  the mirror's node differed from her body's on {mirrorDifferences} frames");
        }

        // The wait reads her body when the host has one and the mirror where it has none: the two must agree on the links left, every frame.
        Console.WriteLine($"  the mirror's links left differed from her body's on {linksDifferences} frames");
        tally.Add(linksDifferences == 0, () => $"the mirror's links left differed from her body's on {linksDifferences} frames");

        // Where each spell lands beside a lone cast of it from rest, and how far her body is behind it: the links she has left at the effect less the
        // lone cast's (the gesture's raise still to play, its return, and anything queued before them). Waiting for her hands, each must land within
        // two world steps of the lone cast (PhysicsClock's 30 Hz gate moves both ends by up to a step: the frame her wind-up starts on, and the frame
        // the effect is sampled on).
        var lones = new Dictionary<uint, (SequenceState State, double LinksLeft)>();
        foreach (var (cast, e, bodyAt) in effects)
        {
            var plan = PlanOf(cast);
            if (!lones.TryGetValue(plan.Spell.Id, out var lone))
            {
                lone = LoneCastEffect(table, animations, plan);
                lones[plan.Spell.Id] = lone;
            }

            var n = cast + 1;
            var behind = bodyAt - lone.LinksLeft;
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  spell {n} ({plan.Spell.Name}) lands at {e} with {bodyAt:F3} s of links left; a lone cast at {lone.State} with {lone.LinksLeft:F3} s: {behind:F3} s behind it"));
            if (wait == CastWait.Hands)
            {
                tally.Add(Math.Abs(behind) <= (2 * PhysicsGlobals.MinQuantum) + 1e-6, () => string.Create(CultureInfo.InvariantCulture, $"spell {n} ({plan.Spell.Name}) lands {behind:F3} s behind a lone cast"));
            }
        }

        foreach (var person in people)
        {
            RemoveFromClientObjects(maint, person.Theirs);
            LeaveClientWorld(image, person.Theirs);
            person.Ours.LeaveWorld();
        }

        if (people.Count > 0)
        {
            RemoveFromClientObjects(maint, body);
        }

        LeaveClientWorld(image, body);
        walker.Physics.LeaveWorld();
        return tally.Report();
    }
}

using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Physics;
using Lifestone.Data.Animation;
using Lifestone.Data.Dat;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.Objects;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;

namespace Lifestone.Client.Session.Grounds.Maps;

/// <summary>
/// A dungeon map's ways that are no walk (a <c>jump</c>, a <c>plate-jump</c>, a <c>drop</c>, a <c>step</c>, a <c>leap</c>, a <c>running-jump</c>, a <c>standing-jump</c>) proved by her body (<see cref="PilotLegs.Prove"/>, docs/dungeon-fit.md, "Routes"): each way's leg is planned on the ghost
/// of her body and played on it in its landblock's physics world, with her Run and Jump. Each way is proved once, on a body of its own in a world of its own (<see cref="ProveFresh"/>), so no proof depends on the ones before it.
/// One instance a thread.
/// </summary>
/// <param name="dats">The dats.</param>
/// <param name="geometry">The geometry library over them.</param>
/// <param name="animations">The animation source over them.</param>
/// <param name="collision">A landblock's collision.</param>
/// <param name="runSkill">Her Run skill, buffs counted.</param>
/// <param name="jumpSkill">Her Jump skill, buffs counted.</param>
public sealed class MapWayLegs(DatSet dats, PhysicsGeometryLibrary geometry, DatAnimationSource animations, Func<LandblockCoord, LandblockCollision> collision, int runSkill, int jumpSkill)
{
    private readonly Dictionary<ushort, LandblockCollision> _collisions = [];
    private readonly Dictionary<(MapWay Way, Vector2? Facing), LegProof?> _proofs = [];

    /// <summary>The server objects that stand in each proof's world (a pedestal in a building's doorway), or none: a dungeon's ways are proved on the dats alone.</summary>
    public IReadOnlyList<OfflineObject> Objects { get; init; } = [];

    /// <summary>A running jump up a wall or across a shaft from a room's floor (docs/dungeon-maps.md, "Jumps up and across").</summary>
    public const string RunningJumpKind = "running-jump";

    /// <summary>A running jump from sill to sill (docs/dungeon-maps.md, "From sill to sill"): its jump key goes down late (<see cref="PilotLeg.LateCharge"/>).</summary>
    public const string SillJumpKind = "sill-jump";

    /// <summary>A standing long jump up or across from a room's floor (docs/dungeon-maps.md, "Jumps up and across").</summary>
    public const string StandingJumpKind = "standing-jump";

    /// <summary>The way kinds that are legs of their own.</summary>
    public static bool IsLeg(MapWay way)
    {
        ArgumentNullException.ThrowIfNull(way);
        return way.Kind is "jump" or "plate-jump" or "drop" or "step" or "leap" or RunningJumpKind or StandingJumpKind or SillJumpKind;
    }

    /// <summary>The leg <paramref name="way"/> asks of her body, or null for a way that is a walk.</summary>
    /// <param name="way">The way.</param>
    /// <param name="facing">The way she faces as it begins (from where she came into the room), or null for the leg's own direction.</param>
    public static PilotLeg? LegOf(MapWay way, Vector2? facing = null)
    {
        ArgumentNullException.ThrowIfNull(way);
        var name = $"0x{way.From:X8}>0x{way.To:X8}";
        var start = way.Approach ?? way.Push;
        return way.Kind switch
        {
            // A pit both ways walked across needs no flight (PitFinder: need 0): a step onto the far floor.
            "jump" when way.NeedMetres is not { } need || need <= 0f => new PilotLeg(PilotLegKind.Step, "walk across " + name, way.From, start, way.To, way.Push) { Facing = facing },
            "jump" => new PilotLeg(PilotLegKind.RunningJump, "jump " + name, way.From, start, way.To, way.Push) { Brink = way.Climb.Count > 0 ? way.Climb[0] : start, NeedMetres = way.NeedMetres ?? 0f, Facing = facing },
            "plate-jump" => new PilotLeg(PilotLegKind.StandingJump, "plate-jump " + name, way.From, start, way.To, way.Push) { NeedMetres = way.NeedMetres ?? 0f, Facing = facing },
            "drop" => new PilotLeg(PilotLegKind.Drop, "drop " + name, way.From, start, way.To, way.Push) { Facing = facing },
            "step" => new PilotLeg(PilotLegKind.Step, "step " + name, way.From, start, way.To, way.Push) { Facing = facing },
            "leap" => new PilotLeg(PilotLegKind.Drop, "leap " + name, way.From, start, way.To, way.Push) { Level = true, Facing = facing },
            RunningJumpKind => new PilotLeg(PilotLegKind.RunningJump, "running-jump " + name, way.From, start, way.To, way.Ledge ?? way.Push) { Brink = way.Climb.Count > 1 ? way.Climb[0] : null, Heading = AimOf(way, start), Facing = facing, Then = HopOff(way, name) },
            SillJumpKind => new PilotLeg(PilotLegKind.RunningJump, "sill-jump " + name, way.From, start, way.To, way.Push) { Brink = way.Climb[0], Heading = AimOf(way, start), Facing = facing, LateCharge = true },
            StandingJumpKind => new PilotLeg(PilotLegKind.StandingJump, "standing-jump " + name, way.From, start, way.To, way.Ledge ?? way.Push) { Heading = AimOf(way, start), Facing = facing, Then = HopOff(way, name) },
            _ => null,
        };
    }

    /// <summary>A jump's heading: from its start toward its aim, the way's last climb point (docs/dungeon-maps.md, "Jumps up and across"), or null without one.</summary>
    private static Vector2? AimOf(MapWay way, Vector3 start) =>
        way.Climb.Count > 0 && new Vector2(way.Climb[^1].X - start.X, way.Climb[^1].Y - start.Y) is var d && d.LengthSquared() > 1e-6f ? Vector2.Normalize(d) : null;

    /// <summary>The hop off a jump's ledge (<see cref="MapWay.Ledge"/>) down to the far room's floor, or null for a jump that ends where it lands.</summary>
    private static PilotLeg? HopOff(MapWay way, string name) =>
        way.Ledge is { } ledge ? new PilotLeg(PilotLegKind.Drop, "hop off the ledge " + name, way.To, ledge, way.To, way.Push) : null;

    /// <summary>Her body's proof of <paramref name="way"/>, or null for a way that is a walk.</summary>
    /// <param name="way">The way.</param>
    /// <param name="facing">The way she faces as it begins, or null for the leg's own direction.</param>
    public LegProof? Prove(MapWay way, Vector2? facing = null)
    {
        ArgumentNullException.ThrowIfNull(way);
        if (_proofs.TryGetValue((way, facing), out var known))
        {
            return known;
        }

        LegProof? proof = null;
        if (LegOf(way, facing) is { } leg)
        {
            var landblock = (ushort)(way.From >> 16);
            if (!_collisions.TryGetValue(landblock, out var blocks))
            {
                _collisions[landblock] = blocks = collision(new LandblockCoord((byte)(landblock >> 8), (byte)(landblock & 0xFF)));
            }

            proof = ProveFresh(dats, geometry, animations, blocks, new OfflinePlayerWeenie(runSkill, jumpSkill), leg, Objects);
        }

        _proofs[(way, facing)] = proof;
        return proof;
    }

    /// <summary>
    /// <see cref="PilotLegs.Prove"/> on a body of its own (<paramref name="weenie"/>'s Run and Jump) in a physics world of its own with <paramref name="collision"/> attached, its clock at 0: a body reused from one proof to the next
    /// does not jump the same (the Lower Reservoir's window jump walked after 229 other proofs on one body and was refused on a fresh one), so every proof starts from the same state. About 1 ms to make (DungeonLegsDatTests).
    /// </summary>
    /// <param name="dats">The dats.</param>
    /// <param name="geometry">The geometry library over them.</param>
    /// <param name="animations">The animation source over them.</param>
    /// <param name="collision">The leg's landblock's collision.</param>
    /// <param name="weenie">The body's weenie.</param>
    /// <param name="leg">The leg.</param>
    /// <param name="objects">The server objects that stand in the world, or null for none.</param>
    public static LegProof ProveFresh(DatSet dats, PhysicsGeometryLibrary geometry, DatAnimationSource animations, LandblockCollision collision, IPhysicsWeenie weenie, PilotLeg leg, IReadOnlyList<OfflineObject>? objects = null)
    {
        var physics = new PhysicsWorld();
        physics.Attach(collision);
        if (objects is { Count: > 0 })
        {
            var host = new ServerObjectPhysicsHost(physics, dats, geometry);
            foreach (var o in objects)
            {
                host.Create(o.Description, o.Position);
            }
        }

        var walker = OfflineWalker.Create(dats, physics, NullLogSink.Instance, weenie, geometry, animations);
        physics.UseTime(0.0);
        var clock = 0.0;
        return PilotLegs.Prove(walker, leg, ref clock);
    }
}

using System.Globalization;
using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Physics;
using Lifestone.Data.Physics.World;
using Lifestone.Data.World;
using PhysicsState = Lifestone.Net.Types.PhysicsState;

namespace Lifestone.Client.Session.Fighter;

/// <summary>What the server would do with a swing asked from where the player stands.</summary>
internal enum SwingGap
{
    /// <summary>It turns him to the target and swings.</summary>
    InReach,

    /// <summary>It charges: the target is past <see cref="SwingReach.StickyMetres"/>.</summary>
    TooFar,

    /// <summary>It charges: a wall, a hill, a step too high for him or another creature is between the two.</summary>
    NoLine,

    /// <summary>Not known: a place, a body or the physics world is missing.</summary>
    Unknown,
}

/// <summary>A target's reach as <see cref="SwingReach.Read"/> found it.</summary>
/// <param name="Gap">The answer.</param>
/// <param name="Metres">The distance between the two bodies as the server measures it, or NaN when it is not known.</param>
/// <param name="Why">The answer in words, for the log.</param>
internal readonly record struct SwingReading(SwingGap Gap, float Metres, string Why)
{
    /// <summary>True when the server swings from here.</summary>
    public bool InReach => Gap == SwingGap.InReach;
}

/// <summary>
/// The distances of ACE's melee attack (<c>Player.HandleActionTargetedMeleeAttack_Inner</c>, Player_Melee.cs:170-213 @95ef426d). It swings at a target within <see cref="MeleeMetres"/>, and within <see cref="StickyMetres"/> at one its body
/// can pass straight to. Anything else it charges at: a straight run that knows no walls and no forbidden cells, so nothing asks for a swing from there (docs/hazzard.md, "A run of swings").
/// </summary>
internal static class SwingReach
{
    /// <summary>ACE's <c>Player.MeleeDistance</c> (Player_Melee.cs:166): this near, it swings whatever stands between.</summary>
    public const float MeleeMetres = 0.6f;

    /// <summary>ACE's <c>Player.StickyDistance</c> (Player_Melee.cs:167): this near, it swings at a target it can see (<c>IsMeleeVisible</c>, WorldObject.cs:380).</summary>
    public const float StickyMetres = 4.0f;

    /// <summary>How far from the target's body <see cref="StandFor"/> stands him, in metres: one short of <see cref="StickyMetres"/>, for what the target moves while he arrives. Lifestone's own.</summary>
    public const float StandMetres = 3.0f;

    /// <summary>How many places round the target <see cref="StandFor"/> tries. Lifestone's own.</summary>
    private const int Headings = 16;

    /// <summary>How far apart the floor is looked for along a line, in metres: the steepest ground a body walks on (<c>PhysicsGlobals.FloorZ</c>) rises 0.56 m in it, and <see cref="IShotCheck.FloorUnder"/> finds a floor 0.6 m up or down.</summary>
    private const float FloorStepMetres = 0.5f;

    /// <summary>
    /// Whether the server would swing at <paramref name="target"/> from where the player's body stands, by where the server has the target (<see cref="LivePositions.OnServer"/>). The distance is ACE's <c>GetCylinderDistance</c> (WorldObject_Use.cs:57): both bodies' Setup radii and heights times their scale.
    /// The line is ACE's <c>IsMeleeVisible</c>: his own body moved straight to the target's, which walls, ground, a step too high for him and other creatures stop.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="target">The target.</param>
    public static SwingReading Read(IGameSessionView session, uint target)
    {
        ArgumentNullException.ThrowIfNull(session);
        return TryPair(session, target, out var pair, out var missing) ? From(session, in pair, pair.Here) : new SwingReading(SwingGap.Unknown, float.NaN, "TODO(swing-reach-unknown): " + missing);
    }

    /// <summary>The distance <see cref="Read"/> measures, or NaN when it is not known.</summary>
    /// <param name="session">The session.</param>
    /// <param name="target">The target.</param>
    public static float Metres(IGameSessionView session, uint target)
    {
        ArgumentNullException.ThrowIfNull(session);
        return TryPair(session, target, out var pair, out _) ? BoltLaunch.CylinderDistance(pair.Here, pair.Me, pair.There, pair.It) : float.NaN;
    }

    /// <summary>
    /// Where to walk so that the server swings at <paramref name="target"/> from there: his own place when it does already, else a place <see cref="StandMetres"/> from the target with floor under it and a clear line, the side he comes from first.
    /// Null when none has both, or a place, a body or the world is not known. Whether a way leads there is the walk's to say.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="target">The target.</param>
    public static CellFrame? StandFor(IGameSessionView session, uint target)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (!TryPair(session, target, out var pair, out _))
        {
            return null;
        }

        if (From(session, in pair, pair.Here).InReach)
        {
            return pair.Here;
        }

        var side = ToHim(in pair);
        for (var i = 0; i < Headings; i++)
        {
            // 0, 1, -1, 2, -2 ... steps round the target.
            var turn = (i % 2 == 0 ? -1 : 1) * ((i + 1) / 2) * (MathF.Tau / Headings);
            var (sin, cos) = MathF.SinCos(turn);
            var way = new Vector2((side.X * cos) - (side.Y * sin), (side.X * sin) + (side.Y * cos));
            if (Stand(session, in pair, way) is { } stand && From(session, in pair, in stand).InReach)
            {
                return stand;
            }
        }

        return null;
    }

    /// <summary>
    /// Keeps his place as one from which no charge gets to <paramref name="target"/>, when <see cref="Read"/> knows nothing in the way: the server or his own body met something the client does not see. <see cref="Read"/> and
    /// <see cref="StandFor"/> then leave out the lines that pass there (<see cref="SwingHold.NoteStuck"/>).
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="target">The target.</param>
    public static void NoteStuck(IGameSessionView session, uint target)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (TryPair(session, target, out var pair, out _) && From(session, in pair, pair.Here).InReach)
        {
            SwingHold.Of(session).NoteStuck(target, pair.There, pair.Here);
        }
    }

    /// <summary>The two bodies and where they stand.</summary>
    private readonly record struct Pair(IShotCheck Shots, CellFrame Here, ShotBody Me, uint Target, CellFrame There, ShotBody It);

    /// <summary><see cref="Read"/> as if he stood at <paramref name="from"/>.</summary>
    private static SwingReading From(IGameSessionView session, in Pair pair, in CellFrame from)
    {
        var metres = BoltLaunch.CylinderDistance(in from, pair.Me, pair.There, pair.It);
        if (metres > StickyMetres)
        {
            return new SwingReading(SwingGap.TooFar, metres, string.Create(CultureInfo.InvariantCulture, $"it is {metres:0.0} m away, and the server swings from {StickyMetres:0.0} m"));
        }

        if (metres <= MeleeMetres)
        {
            return new SwingReading(SwingGap.InReach, metres, string.Create(CultureInfo.InvariantCulture, $"{metres:0.0} m away"));
        }

        foreach (var spot in SwingHold.Of(session).StuckAt(pair.Target, pair.There))
        {
            if (Meets(in pair, in from, in spot, pair.Me))
            {
                return new SwingReading(SwingGap.NoLine, metres, string.Create(CultureInfo.InvariantCulture, $"it is {metres:0.0} m away, and a charge on this line got stuck"));
            }
        }

        if (Between(session, in pair, in from) is { } other)
        {
            return new SwingReading(SwingGap.NoLine, metres, string.Create(CultureInfo.InvariantCulture, $"it is {metres:0.0} m away and '{other.Name}' stands between"));
        }

        // The sweep is one sphere at half his height, so it passes over a ledge that his feet do not climb.
        var touch = Short(in pair, in from);
        return pair.Shots.SweepPlayer(session, in from, in touch) switch
        {
            { Line: BoltLine.Clear } when FloorAlong(session, in pair, in from, from.GetOffset(touch)) is null =>
                new SwingReading(SwingGap.NoLine, metres, string.Create(CultureInfo.InvariantCulture, $"it is {metres:0.0} m away and the floor between is a step too high or too deep")),
            { Line: BoltLine.Clear } => new SwingReading(SwingGap.InReach, metres, string.Create(CultureInfo.InvariantCulture, $"{metres:0.0} m away in a clear line")),
            { Line: BoltLine.Blocked } swept => new SwingReading(SwingGap.NoLine, metres, string.Create(CultureInfo.InvariantCulture, $"it is {metres:0.0} m away and something stands between, {from.GetOffset(swept.Reached).Length():0.0} m from him")),
            _ => new SwingReading(SwingGap.Unknown, metres, "TODO(swing-reach-unknown): the ground between the two is not loaded"),
        };
    }

    /// <summary>
    /// The creature his body meets before the target's, or null. On ACE every creature stops it (<c>ObjCell.FindObjCollisions</c>, Physics/Common/ObjCell.cs:150: only a missile passes the ones it is not aimed at, Physics/ObjectInfo.cs:71),
    /// a dying one too until its corpse lies there. A player does not (Physics/PhysicsObj.cs:403), nor an ethereal one, as a pet is (Pet.cs:55). A creature whose Setup does not load has no body to meet.
    /// </summary>
    private static WorldObject? Between(IGameSessionView session, in Pair pair, in CellFrame from)
    {
        foreach (var o in session.State.Objects.All)
        {
            if ((o.ItemType & ItemTypeIds.Creature) != 0 && o.Guid != pair.Target && !o.IsSelf && (o.DescriptionFlags & WorldObjectTable.PlayerFlag) == 0 && (o.State & PhysicsState.Ethereal) == 0
                && session.Live.OnServer(o) is { } at && pair.Shots.Body(o) is { } body && Meets(in pair, in from, in at, in body))
            {
                return o;
            }
        }

        return null;
    }

    /// <summary>Whether a body at <paramref name="at"/> stands in his way from <paramref name="from"/>, up to where he and the target touch.</summary>
    private static bool Meets(in Pair pair, in CellFrame from, in CellFrame at, in ShotBody body)
    {
        var way = from.GetOffset(pair.There);
        var end = way * ToTouch(in pair, way);
        var place = from.GetOffset(at);
        var (centre, to, radii) = (new Vector2(place.X, place.Y), new Vector2(end.X, end.Y), PhysicsShotCheck.SweptRadius(pair.Me) + PhysicsShotCheck.SweptRadius(in body));
        return NpcBodies.SegmentDistance(centre, Vector2.Zero, to) < radii && NpcBodies.SharesHeight(centre, place.Z, body.Height, radii, Vector2.Zero, 0f, to, end.Z);
    }

    /// <summary>The place <see cref="StandMetres"/> from the target's body along <paramref name="way"/>: the floor followed out from its feet, and his body passes from it to there. Null when there is none.</summary>
    private static CellFrame? Stand(IGameSessionView session, in Pair pair, Vector2 way)
    {
        if (FloorAlong(session, in pair, pair.There, new Vector3(way * (pair.Me.Radius + pair.It.Radius + StandMetres), 0f)) is not { } floor)
        {
            return null;
        }

        // Outward too: a sweep that starts inside a wall passes out of its back (PhysicsWorld.SweepBolt), and its end names the cell he stands in.
        return pair.Shots.SweepPlayer(session, Short(in pair, in floor), in floor) is { Line: BoltLine.Clear } outward ? outward.Reached : null;
    }

    /// <summary>Follows the floor from <paramref name="from"/> as far as <paramref name="way"/> goes level, and returns where it ends. Null where the next piece of it is a step up or down that no body makes, or there is none.</summary>
    private static CellFrame? FloorAlong(IGameSessionView session, in Pair pair, in CellFrame from, Vector3 way)
    {
        var level = new Vector2(way.X, way.Y);
        var pieces = (int)MathF.Ceiling(level.Length() / FloorStepMetres);
        var floor = from;
        for (var i = 1; i <= pieces; i++)
        {
            if (pair.Shots.FloorUnder(session, Off(in from, new Vector3(level * i / pieces, floor.Origin.Z - from.Origin.Z))) is not { } next)
            {
                return null;
            }

            floor = next;
        }

        return floor;
    }

    private static bool TryPair(IGameSessionView session, uint target, out Pair pair, out string missing)
    {
        pair = default;
        var objects = session.State.Objects;
        if ((session.Actions.Move.BodyPosition ?? session.State.Self.Position) is not { } here)
        {
            missing = "his own place is not known";
            return false;
        }

        if (!objects.TryGet(target, out var it) || session.Live.OnServer(it) is not { } there)
        {
            missing = "the target's place is not known";
            return false;
        }

        if (session.Actions.Shots is not { } shots)
        {
            missing = "there is no physics world to measure in";
            return false;
        }

        if (!objects.TryGet(session.State.Self.Guid, out var self) || shots.Body(self) is not { } mine || shots.Body(it) is not { } its)
        {
            missing = "the size of one of the two bodies is not known";
            return false;
        }

        pair = new Pair(shots, here, mine, target, there, its);
        missing = string.Empty;
        return true;
    }

    /// <summary>The level direction from the target to him, of length 1.</summary>
    private static Vector2 ToHim(in Pair pair)
    {
        var offset = pair.There.GetOffset(pair.Here);
        var level = new Vector2(offset.X, offset.Y);
        return level.LengthSquared() > 1e-6f ? Vector2.Normalize(level) : Vector2.UnitY;
    }

    /// <summary>Where his body comes to the target's on the straight line from <paramref name="from"/>, feet to feet. On a slope a place level with the target's feet is under the ground.</summary>
    private static CellFrame Short(in Pair pair, in CellFrame from)
    {
        var way = from.GetOffset(pair.There);
        return Off(pair.There, way * (ToTouch(in pair, way) - 1f));
    }

    /// <summary>
    /// The share of <paramref name="way"/> before the two bodies touch: nearer than their physics radii together, and the upper one's feet no higher than the lower one's head. The one sphere of <see cref="IShotCheck.SweepPlayer"/> leaves the
    /// same piece of his body out at the head and at the feet, so it goes that much farther; else it would stop short of the floor between two storeys.
    /// </summary>
    private static float ToTouch(in Pair pair, Vector3 way)
    {
        var radii = PhysicsShotCheck.SweptRadius(pair.Me) + PhysicsShotCheck.SweptRadius(pair.It);
        var flat = new Vector2(way.X, way.Y).Length();
        var rise = MathF.Abs(way.Z);
        var height = (way.Z > 0f ? pair.Me.Height : pair.It.Height) - MathF.Max(0f, (pair.Me.Height / 2f) - PhysicsShotCheck.SweptRadius(pair.Me));
        return MathF.Max(flat > radii ? 1f - (radii / flat) : 0f, rise > height ? 1f - (height / rise) : 0f);
    }

    private static CellFrame Off(in CellFrame place, Vector3 by)
    {
        var cell = place.CellId;
        var origin = place.Frame.Origin + by;
        if (LandDefs.IsOutdoorCell(cell))
        {
            LandDefs.AdjustToOutside(ref cell, ref origin);
        }

        return new CellFrame(cell, place.Frame with { Origin = origin });
    }
}

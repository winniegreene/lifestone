using System.Globalization;
using System.Numerics;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Physics;
using Lifestone.Data.Physics.World;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Fighter;

/// <summary>What the server would do with a swing asked from where the player stands.</summary>
internal enum SwingGap
{
    /// <summary>It turns him to the target and swings.</summary>
    InReach,

    /// <summary>It charges: the target is past <see cref="SwingReach.StickyMetres"/>.</summary>
    TooFar,

    /// <summary>It charges: something stands between the two.</summary>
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

    /// <summary>
    /// Whether the server would swing at <paramref name="target"/> from where the player's body stands. The distance is ACE's <c>GetCylinderDistance</c> (WorldObject_Use.cs:57): both bodies' Setup radii and heights times their scale.
    /// The line is ACE's <c>IsMeleeVisible</c>: his own body swept straight to the target's.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="target">The target.</param>
    public static SwingReading Read(IGameSessionView session, uint target)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (!TryPair(session, target, out var pair, out var missing))
        {
            return new SwingReading(SwingGap.Unknown, float.NaN, "TODO(swing-reach-unknown): " + missing);
        }

        var metres = BoltLaunch.CylinderDistance(pair.Here, pair.Me, pair.There, pair.It);
        if (metres > StickyMetres)
        {
            return new SwingReading(SwingGap.TooFar, metres, string.Create(CultureInfo.InvariantCulture, $"it is {metres:0.0} m away, and the server swings from {StickyMetres:0.0} m"));
        }

        if (metres <= MeleeMetres)
        {
            return new SwingReading(SwingGap.InReach, metres, string.Create(CultureInfo.InvariantCulture, $"{metres:0.0} m away"));
        }

        var touch = Around(in pair, ToHim(in pair), pair.Me.Radius + pair.It.Radius);
        return pair.Shots.SweepPlayer(session, pair.Here, in touch) switch
        {
            { Line: BoltLine.Clear } => new SwingReading(SwingGap.InReach, metres, string.Create(CultureInfo.InvariantCulture, $"{metres:0.0} m away in a clear line")),
            { Line: BoltLine.Blocked } swept => new SwingReading(SwingGap.NoLine, metres, string.Create(CultureInfo.InvariantCulture, $"it is {metres:0.0} m away and something stands between, {pair.Here.GetOffset(swept.Reached).Length():0.0} m from him")),
            _ => new SwingReading(SwingGap.Unknown, metres, "TODO(swing-reach-unknown): the ground between the two is not loaded"),
        };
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

        if (Read(session, target).InReach)
        {
            return pair.Here;
        }

        var bodies = pair.Me.Radius + pair.It.Radius;
        var side = ToHim(in pair);
        for (var i = 0; i < Headings; i++)
        {
            // 0, 1, -1, 2, -2 ... steps round the target.
            var turn = (i % 2 == 0 ? -1 : 1) * ((i + 1) / 2) * (MathF.Tau / Headings);
            var (sin, cos) = MathF.SinCos(turn);
            var way = new Vector2((side.X * cos) - (side.Y * sin), (side.X * sin) + (side.Y * cos));
            var touch = Around(in pair, way, bodies);
            var far = Around(in pair, way, bodies + StandMetres);
            if (pair.Shots.SweepPlayer(session, in touch, in far) is { Line: BoltLine.Clear } outward
                && pair.Shots.FloorUnder(session, outward.Reached) is { } stand
                && BoltLaunch.CylinderDistance(in stand, pair.Me, pair.There, pair.It) <= StickyMetres
                && pair.Shots.SweepPlayer(session, in stand, in touch) is { Line: BoltLine.Clear })
            {
                return stand;
            }
        }

        return null;
    }

    /// <summary>The two bodies and where they stand.</summary>
    private readonly record struct Pair(IShotCheck Shots, CellFrame Here, ShotBody Me, CellFrame There, ShotBody It);

    private static bool TryPair(IGameSessionView session, uint target, out Pair pair, out string missing)
    {
        pair = default;
        var objects = session.State.Objects;
        if ((session.Actions.Move.BodyPosition ?? session.State.Self.Position) is not { } here)
        {
            missing = "his own place is not known";
            return false;
        }

        if (!objects.TryGet(target, out var it) || session.Live.At(it) is not { } there)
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

        pair = new Pair(shots, here, mine, there, its);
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

    /// <summary>The place <paramref name="metres"/> from the target's feet along <paramref name="way"/>, at their height.</summary>
    private static CellFrame Around(in Pair pair, Vector2 way, float metres)
    {
        var cell = pair.There.CellId;
        var origin = pair.There.Frame.Origin + new Vector3(way * metres, 0f);
        if (LandDefs.IsOutdoorCell(cell))
        {
            LandDefs.AdjustToOutside(ref cell, ref origin);
        }

        return new CellFrame(cell, pair.There.Frame with { Origin = origin });
    }
}

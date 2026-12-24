using System.Globalization;
using System.Numerics;
using Lifestone.Client.Session.Grounds.Maps;

namespace Lifestone.Client.Movement.Wayfinding;

/// <summary>One creature as the wake planner reads it (<see cref="WakeReach"/>): where it stands and what ACE's waking and alerting read of its kind.</summary>
/// <param name="Guid">Its object id.</param>
/// <param name="Wcid">Its weenie class.</param>
/// <param name="Name">Its name.</param>
/// <param name="Centre">Where the client draws it, global metres (<see cref="NavPoint.Global"/>).</param>
/// <param name="BodyRadius">Its body's radius in metres (its Setup's radius times its scale, as the creature feed reads it).</param>
/// <param name="SightMetres">Its VisualAwarenessRange times the server's scale, as the bestiary answers it (<c>Bestiary.Alerting</c>).</param>
/// <param name="HearingMetres">Its AuralAwarenessRange, else its sight, times the server's scale (<c>Bestiary.Alerting</c>).</param>
/// <param name="Kind">Its CreatureType, or null.</param>
/// <param name="FriendKind">Its FriendType, or null.</param>
/// <param name="ToleranceBits">Its Tolerance bits.</param>
/// <param name="OnHer">True when it is already on her (chasing her, or heard attacking her): it is awake, no wake of hers is left to plan; the run past and the as-they-come rule have it.</param>
/// <param name="Z">Its feet's height in its landblock's frame, NaN when not known or outdoors (the storey band, <see cref="NavCreatures.SameStorey"/>).</param>
public readonly record struct WakeCreature(uint Guid, uint Wcid, string Name, Vector2 Centre, float BodyRadius, float SightMetres, float HearingMetres, int? Kind, int? FriendKind, int ToleranceBits, bool OnHer = false, float Z = float.NaN)
{
    /// <summary>True when its Tolerance lets her approach wake it (no bit of <see cref="WakeReach.WakeBlockingTolerance"/>).</summary>
    public bool Wakes => (ToleranceBits & WakeReach.WakeBlockingTolerance) == 0;

    /// <summary>True when its Tolerance lets a friend's alert wake it (no bit of <see cref="WakeReach.AlertBlockingTolerance"/>).</summary>
    public bool Answers => (ToleranceBits & WakeReach.AlertBlockingTolerance) == 0;

    /// <summary>The wake disc's radius, centre to centre: its sight plus both bodies' radii (ACE measures between the two cylinders).</summary>
    /// <param name="herRadius">Her body's radius.</param>
    public float Disc(float herRadius) => SightMetres + BodyRadius + herRadius;
}

/// <summary>One point of the route ahead: global metres and, indoors, the walk's height there (NaN outdoors).</summary>
/// <param name="At">The point, global metres.</param>
/// <param name="Z">The walk's height there, NaN outdoors.</param>
public readonly record struct WakePoint(Vector2 At, float Z = float.NaN);

/// <summary>What the wake planner reads besides the route and the creatures.</summary>
public sealed record WakeReachOptions
{
    /// <summary>Her body's radius in metres (the tile's body, <see cref="NavCreatures.PlayerRadiusMetres"/>).</summary>
    public float HerRadiusMetres { get; init; } = NavCreatures.PlayerRadiusMetres;

    /// <summary>
    /// How far her opening spell reaches, planar, centre to centre (ACE's <c>Player.VerifySpellRange</c>, Player_Magic.cs:481-506 @95ef426d, as the fight-back reads it: <c>Skirmish.SpellReach</c>); 0 when not read: no spot is then
    /// in reach and the pull is made at the disc's edge.
    /// </summary>
    public float ReachMetres { get; init; }

    /// <summary>How far outside a disc a pull spot keeps, in metres (Lifestone's own: the walker's off-route slack, <see cref="NavRunner.SkipOffRouteMetres"/>, so the body standing there is outside the disc).</summary>
    public float SpotMarginMetres { get; init; } = NavRunner.SkipOffRouteMetres;

    /// <summary>The step the spot search walks back along the route, in metres (the creature layer's sampling step, <see cref="NavCreatures.SampleMetres"/>).</summary>
    public float SpotStepMetres { get; init; } = NavCreatures.SampleMetres;

    /// <summary>
    /// Whether her bolt flies clear from a point of the route to a creature, as the fight-back's shot check sweeps it; null when not read (every point in reach counts, and the cast's own check decides). With it, a spot is in reach
    /// only where the line is clear.
    /// </summary>
    public Func<WakePoint, WakeCreature, bool>? LineClear { get; init; }

    /// <summary>The least distance along the route between two points whose line is swept, in metres (Lifestone's own: it bounds the sweeps of one spot search to one each 2 m of the window).</summary>
    public float LineStepMetres { get; init; } = 2f;
}

/// <summary>A creature the route keeps out of its wake disc.</summary>
/// <param name="Creature">The creature.</param>
/// <param name="DiscMetres">Its wake disc, centre to centre.</param>
/// <param name="ClosestMetres">The route's closest pass, centre to centre.</param>
/// <param name="ClosestArcMetres">Where along the route that pass is, metres from her.</param>
public readonly record struct WakeBypass(WakeCreature Creature, float DiscMetres, float ClosestMetres, float ClosestArcMetres)
{
    /// <summary>How far outside the disc the route passes.</summary>
    public float ClearanceMetres => ClosestMetres - DiscMetres;
}

/// <summary>A creature that never wakes on her approach: its Tolerance keeps it idle (it may still answer a friend's alert, <see cref="WakeCreature.Answers"/>).</summary>
/// <param name="Creature">The creature.</param>
public readonly record struct WakeIdle(WakeCreature Creature);

/// <summary>A creature the waker's alert wakes with it (ACE's <c>AlertFriendly</c>).</summary>
/// <param name="Creature">The friend.</param>
/// <param name="CallMetres">Its cylinder distance from the waker, metres (at most its hearing).</param>
public readonly record struct WakeFriend(WakeCreature Creature, float CallMetres);

/// <summary>Where she opens a group's fight on purpose (<see cref="WakeReach"/>).</summary>
/// <param name="At">The spot, global metres, on the route.</param>
/// <param name="ArcMetres">How far along the route it is, metres from her.</param>
/// <param name="WakerMetres">Its planar distance to the waker, centre to centre.</param>
/// <param name="InReach">True when her opening spell reaches the waker from it.</param>
/// <param name="Clear">True when it stands outside every wake disc still asleep (so standing there wakes nothing).</param>
/// <param name="Why">The choice in words.</param>
/// <param name="LineBlocked">True when points of the route were in her reach and outside every disc, but her bolt had no clear line from any of them (<see cref="WakeReachOptions.LineClear"/>): no spot to pull from.</param>
public readonly record struct WakeSpot(Vector2 At, float ArcMetres, float WakerMetres, bool InReach, bool Clear, string Why, bool LineBlocked = false);

/// <summary>
/// One way to open a group's fight (<see cref="WakeGroup.Openers"/>): the member she opens on with her bolt, and the creatures its own call wakes (ACE's <c>AlertFriendly</c> from it: its kind and friend kind within their hearing of it). A
/// bolt wakes any creature but one whose Tolerance holds NoAttack or Monster (<c>Player.OnAttackMonster</c>, Player_Monster.cs:36-53 @95ef426d), so a member that sleeps through her approach can still be opened on.
/// </summary>
/// <param name="Target">The member she opens on.</param>
/// <param name="DiscMetres">Its wake disc.</param>
/// <param name="Calls">The creatures its call wakes with it.</param>
/// <param name="Spot">Where she opens on it from, or null when no point before the group's entry stands outside the discs.</param>
public sealed record WakeOpener(WakeCreature Target, float DiscMetres, IReadOnlyList<WakeFriend> Calls, WakeSpot? Spot)
{
    /// <summary>The creatures that wake when she opens on it: it and its calls.</summary>
    public int Count => 1 + Calls.Count;

    /// <summary>True when her bolt wakes it (no NoAttack or Monster bit: <c>PlayerCombatPet_RetaliateExclude</c>, Creature_Combat.cs:1111).</summary>
    public bool Opens => (Target.ToleranceBits & WakeReach.BoltBlockingTolerance) == 0;

    /// <summary>The piece of <paramref name="of"/> this opening wakes, as a group of its own (its target the waker).</summary>
    /// <param name="of">The group it opens.</param>
    public WakeGroup AsGroup(WakeGroup of) => new(of.Order, Target, DiscMetres, of.EntryArcMetres, of.EntryAt, Calls, Spot);
}

/// <summary>One group the route cannot keep out of: the creature whose disc it enters first, and the friends that creature wakes.</summary>
/// <param name="Order">Its place along the route (0: the first).</param>
/// <param name="Waker">The creature whose disc the route enters.</param>
/// <param name="DiscMetres">Its wake disc.</param>
/// <param name="EntryArcMetres">Where along the route the disc is entered, metres from her.</param>
/// <param name="EntryAt">The entry point, global metres.</param>
/// <param name="Friends">The creatures its alert wakes with it.</param>
/// <param name="Spot">Where she opens the fight on purpose, or null when no point before the entry stands outside the discs.</param>
public sealed record WakeGroup(int Order, WakeCreature Waker, float DiscMetres, float EntryArcMetres, Vector2 EntryAt, IReadOnlyList<WakeFriend> Friends, WakeSpot? Spot)
{
    /// <summary>The creatures that wake: the waker and its friends.</summary>
    public int Count => 1 + Friends.Count;

    /// <summary>The waker and its friends, the waker first.</summary>
    public IEnumerable<WakeCreature> Members => Friends.Select(f => f.Creature).Prepend(Waker);

    /// <summary>The group's guids, in a fixed order (the waker first, then the friends by guid): the key of a decision about it.</summary>
    public string Key => string.Join(',', Members.Select(m => m.Guid.ToString("X8", CultureInfo.InvariantCulture)));

    /// <summary>
    /// The ways to open it: one for each member, the waker's first (its calls are the group's friends), then the friends by guid. Opening on a member at the group's edge wakes only the creatures within hearing of that member, which
    /// can be fewer: a group too many at once can be taken in pieces (<see cref="WakeOpener.AsGroup"/>). Empty for a group made by hand.
    /// </summary>
    public IReadOnlyList<WakeOpener> Openers { get; init; } = [];
}

/// <summary>What <see cref="WakeReach.Plan"/> answers.</summary>
/// <param name="RouteMetres">The route's length.</param>
/// <param name="Groups">The groups the route cannot keep out of, in the order it meets them.</param>
/// <param name="Bypassed">The creatures it keeps out of their wake discs (none of a group), nearest pass first.</param>
/// <param name="NeverWake">The creatures whose Tolerance keeps them idle on her approach (none of a group).</param>
/// <param name="OnHer">How many creatures were already on her (left to the run past).</param>
public sealed record WakeReachPlan(float RouteMetres, IReadOnlyList<WakeGroup> Groups, IReadOnlyList<WakeBypass> Bypassed, IReadOnlyList<WakeIdle> NeverWake, int OnHer)
{
    /// <summary>No route, no creature.</summary>
    public static WakeReachPlan Empty { get; } = new(0f, [], [], [], 0);
}

/// <summary>
/// The route ahead of a walk against every creature's wake disc, by ACE's rule for when a monster wakes on a player and whom it calls: the groups in
/// the order the route meets them, each member's opener and spot, the creatures it keeps clear of and the ones that never wake. Pure: the route and the
/// creatures in, the plan out; it holds no state of its own. The rule and its ACE sources are docs/session.md section 200.1, the plan 200.4.
/// </summary>
public static class WakeReach
{
    /// <summary>
    /// The Tolerance bits that keep a creature idle when a player comes near (ACE's <c>PlayerCombatPet_MoveExclude</c>: NoAttack 1, Appraise 2, Provoke 8, Retaliate 64, Monster 128; Creature_Combat.cs:1101 and 1137-1141 @95ef426d):
    /// the dungeon maps' own read (<see cref="SpotFacts.WakeBlockingTolerance"/>).
    /// </summary>
    public const int WakeBlockingTolerance = SpotFacts.WakeBlockingTolerance;

    /// <summary>The Tolerance bits that keep a bolt of hers from waking a creature (ACE's <c>PlayerCombatPet_RetaliateExclude</c>: NoAttack 1, Monster 128; Creature_Combat.cs:1111, read by <c>Player.OnAttackMonster</c>, Player_Monster.cs:48).</summary>
    public const int BoltBlockingTolerance = 1 | 128;

    /// <summary>The Tolerance bits that keep a creature from answering a friend's alert (ACE's <c>AlertExclude</c>: NoAttack 1, Provoke 8; Creature_Combat.cs:1116, Monster_Awareness.cs:458): the dungeon maps' (<see cref="SpotFacts.AlertBlockingTolerance"/>).</summary>
    public const int AlertBlockingTolerance = SpotFacts.AlertBlockingTolerance;

    /// <summary>The plan of <paramref name="route"/> (her place first) against <paramref name="creatures"/> (see the class).</summary>
    /// <param name="route">The route ahead, her place first.</param>
    /// <param name="creatures">The creatures the client holds near it.</param>
    /// <param name="options">Her reach and the spot's rules.</param>
    public static WakeReachPlan Plan(IReadOnlyList<WakePoint> route, IReadOnlyList<WakeCreature> creatures, WakeReachOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(route);
        ArgumentNullException.ThrowIfNull(creatures);
        options ??= new WakeReachOptions();
        if (route.Count == 0)
        {
            return WakeReachPlan.Empty;
        }

        var arcs = Arcs(route);
        var her = options.HerRadiusMetres;
        var entries = new List<(int Index, float Arc, Vector2 At)>();
        var closest = new Dictionary<int, (float Metres, float Arc)>();
        var onHer = 0;
        for (var i = 0; i < creatures.Count; i++)
        {
            var c = creatures[i];
            if (c.OnHer)
            {
                onHer++;
                continue;
            }

            var disc = c.Disc(her);
            closest[i] = Closest(route, arcs, c);
            if (c.Wakes && Entry(route, arcs, c, disc) is { } entry)
            {
                entries.Add((i, entry.Arc, entry.At));
            }
        }

        entries.Sort((a, b) => a.Arc != b.Arc ? a.Arc.CompareTo(b.Arc) : creatures[a.Index].Guid.CompareTo(creatures[b.Index].Guid));
        var grouped = new HashSet<int>();
        var groups = new List<WakeGroup>();
        var windowStart = 0f;
        foreach (var (index, arc, at) in entries)
        {
            if (grouped.Contains(index))
            {
                continue; // a friend of an earlier waker: already awake when the route reaches its own disc
            }

            var earlier = new HashSet<int>(grouped); // the creatures of the groups before: awake by the time she reaches this one
            var waker = creatures[index];
            var friends = Calls(creatures, index, earlier);
            grouped.Add(index);
            foreach (var f in friends)
            {
                grouped.Add(IndexOf(creatures, f.Creature.Guid));
            }

            var group = new WakeGroup(groups.Count, waker, waker.Disc(her), arc, at, friends, null);
            var openers = new List<WakeOpener>();
            foreach (var member in group.Members)
            {
                var m = IndexOf(creatures, member.Guid);
                var calls = m == index ? friends : Calls(creatures, m, earlier);
                openers.Add(new WakeOpener(member, member.Disc(her), calls, Spot(route, arcs, creatures, grouped, group, member, windowStart, options)));
            }

            groups.Add(group with { Spot = openers[0].Spot, Openers = openers });
            windowStart = arc;
        }

        var bypassed = new List<WakeBypass>();
        var idle = new List<WakeIdle>();
        for (var i = 0; i < creatures.Count; i++)
        {
            var c = creatures[i];
            if (c.OnHer || grouped.Contains(i))
            {
                continue;
            }

            if (!c.Wakes)
            {
                idle.Add(new WakeIdle(c));
                continue;
            }

            var (metres, at) = closest[i];
            bypassed.Add(new WakeBypass(c, c.Disc(her), metres, at));
        }

        bypassed.Sort((a, b) => a.ClearanceMetres.CompareTo(b.ClearanceMetres));
        return new WakeReachPlan(arcs[^1], groups, bypassed, idle, onHer);
    }

    /// <summary>
    /// The group <paramref name="waker"/> brings when it wakes, composed as <see cref="Plan"/> composes one: it first, then the creatures its call wakes (<see cref="Calls"/>). Made by hand for a creature awake already: no entry
    /// along a route, no spot and no openers.
    /// </summary>
    /// <param name="creatures">The creatures the client holds.</param>
    /// <param name="waker">Its index in <paramref name="creatures"/>.</param>
    /// <param name="herRadius">Her body's radius in metres.</param>
    public static WakeGroup Called(IReadOnlyList<WakeCreature> creatures, int waker, float herRadius = NavCreatures.PlayerRadiusMetres)
    {
        ArgumentNullException.ThrowIfNull(creatures);
        var w = creatures[waker];
        return new WakeGroup(0, w, w.Disc(herRadius), 0f, w.Centre, Calls(creatures, waker, []), null);
    }

    /// <summary>True when <paramref name="other"/> answers <paramref name="waker"/>'s alert by kind: of its CreatureType, or of its FriendType (<c>AlertFriendly</c>, Monster_Awareness.cs:463-464).</summary>
    /// <param name="waker">The creature that woke.</param>
    /// <param name="other">The creature it may call.</param>
    public static bool Kin(in WakeCreature waker, in WakeCreature other) =>
        (other.Kind is { } kind && (kind == waker.Kind || kind == waker.FriendKind));

    /// <summary>
    /// The creatures <paramref name="self"/>'s call wakes when it wakes (ACE's <c>AlertFriendly</c>, see the class): not on her, not in <paramref name="awake"/>, answering a call, its kin, on its storey indoors, within their own hearing of it
    /// cylinder to cylinder; by guid.
    /// </summary>
    private static List<WakeFriend> Calls(IReadOnlyList<WakeCreature> creatures, int self, HashSet<int> awake)
    {
        var w = creatures[self];
        var calls = new List<WakeFriend>();
        for (var j = 0; j < creatures.Count; j++)
        {
            var o = creatures[j];
            if (j != self && !awake.Contains(j) && AnswersCall(in w, in o, out var call))
            {
                calls.Add(new WakeFriend(o, call));
            }
        }

        calls.Sort((a, b) => a.Creature.Guid.CompareTo(b.Creature.Guid));
        return calls;
    }

    // The fight's sight check runs while moving. Count the same group as Called without allocating or sorting it.
    internal static int PullSize(IReadOnlyList<WakeCreature> creatures, int self)
    {
        var waker = creatures[self];
        var count = 1;
        for (var i = 0; i < creatures.Count; i++)
        {
            if (i != self && AnswersCall(in waker, creatures[i], out _))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>The creatures that waking <paramref name="self"/> brings: it first, then those its call wakes, as <see cref="PullSize"/> counts them.</summary>
    internal static void PullMembers(IReadOnlyList<WakeCreature> creatures, int self, List<WakeCreature> into)
    {
        var waker = creatures[self];
        into.Clear();
        into.Add(waker);
        for (var i = 0; i < creatures.Count; i++)
        {
            if (i != self && AnswersCall(in waker, creatures[i], out _))
            {
                into.Add(creatures[i]);
            }
        }
    }

    private static bool AnswersCall(in WakeCreature waker, in WakeCreature other, out float metres)
    {
        metres = 0;
        if (other.OnHer || !other.Answers || !Kin(waker, other) || !Counts(other.Z, waker.Z))
        {
            return false;
        }

        metres = Math.Max(0f, Vector2.Distance(waker.Centre, other.Centre) - waker.BodyRadius - other.BodyRadius);
        return metres <= other.HearingMetres;
    }

    /// <summary>The route's length at each of its points.</summary>
    private static float[] Arcs(IReadOnlyList<WakePoint> route)
    {
        var arcs = new float[route.Count];
        for (var i = 1; i < route.Count; i++)
        {
            arcs[i] = arcs[i - 1] + Vector2.Distance(route[i - 1].At, route[i].At);
        }

        return arcs;
    }

    /// <summary>The walk's height <paramref name="t"/> of the way along segment <paramref name="i"/> (NaN outdoors).</summary>
    private static float ZAt(IReadOnlyList<WakePoint> route, int i, float t) =>
        float.IsNaN(route[i].Z) || float.IsNaN(route[i + 1].Z) ? float.NaN : route[i].Z + ((route[i + 1].Z - route[i].Z) * t);

    /// <summary>True when a creature at <paramref name="creatureZ"/> counts for the walk at <paramref name="z"/>: outdoors (NaN) always, indoors within the storey band.</summary>
    private static bool Counts(float creatureZ, float z) => float.IsNaN(z) || NavCreatures.SameStorey(creatureZ, z);

    /// <summary>
    /// The first point of the route within <paramref name="disc"/> of <paramref name="c"/>, exactly per segment (ACE wakes at <c>&lt;=</c>), or null. A route that starts inside the disc and leaves it with no step nearer the creature
    /// (the planner's way out of a wall it stands in, <c>PathPlanner.ScarBlocks</c>) is leaving, not entering: its entry is the first step nearer the creature while inside, or the first coming back in after it left.
    /// </summary>
    private static (float Arc, Vector2 At)? Entry(IReadOnlyList<WakePoint> route, float[] arcs, in WakeCreature c, float disc)
    {
        if (route.Count == 1)
        {
            return Vector2.Distance(route[0].At, c.Centre) <= disc && Counts(c.Z, route[0].Z) ? (0f, route[0].At) : null;
        }

        var r2 = disc * disc;
        var leaving = Vector2.DistanceSquared(route[0].At, c.Centre) <= r2;
        for (var i = 0; i + 1 < route.Count; i++)
        {
            var a = route[i].At;
            var d = route[i + 1].At - a;
            var f = a - c.Centre;
            var dd = Vector2.Dot(d, d);
            var fd = Vector2.Dot(f, d);
            var ff = Vector2.Dot(f, f);
            float t;
            if (leaving && ff <= r2 && fd >= 0f)
            {
                continue; // inside from the start and no nearer along this step: on the way out
            }

            leaving &= ff <= r2;
            if (ff <= r2)
            {
                t = 0f;
            }
            else if (dd <= 0f)
            {
                continue;
            }
            else
            {
                var disc2 = (fd * fd) - (dd * (ff - r2));
                if (disc2 < 0f)
                {
                    continue;
                }

                t = (-fd - MathF.Sqrt(disc2)) / dd;
                if (t < 0f || t > 1f)
                {
                    continue;
                }
            }

            if (!Counts(c.Z, ZAt(route, i, t)))
            {
                continue; // indoors, another storey here: the disc is not entered on this segment
            }

            return (arcs[i] + (t * MathF.Sqrt(dd)), a + (t * d));
        }

        return null;
    }

    /// <summary>The route's closest pass to <paramref name="c"/> (centre to centre) and where along it, on the segments where it counts; infinity when it counts on none.</summary>
    private static (float Metres, float Arc) Closest(IReadOnlyList<WakePoint> route, float[] arcs, in WakeCreature c)
    {
        var best = (Metres: float.PositiveInfinity, Arc: 0f);
        if (route.Count == 1)
        {
            return Counts(c.Z, route[0].Z) ? (Vector2.Distance(route[0].At, c.Centre), 0f) : best;
        }

        for (var i = 0; i + 1 < route.Count; i++)
        {
            var a = route[i].At;
            var d = route[i + 1].At - a;
            var dd = Vector2.Dot(d, d);
            var t = dd <= 0f ? 0f : Math.Clamp(Vector2.Dot(c.Centre - a, d) / dd, 0f, 1f);
            if (!Counts(c.Z, ZAt(route, i, t)))
            {
                continue;
            }

            var metres = Vector2.Distance(a + (t * d), c.Centre);
            if (metres < best.Metres)
            {
                best = (metres, arcs[i] + (t * MathF.Sqrt(dd)));
            }
        }

        return best;
    }

    /// <summary>The point <paramref name="arc"/> metres along the route, with the walk's height there.</summary>
    private static WakePoint PointAt(IReadOnlyList<WakePoint> route, float[] arcs, float arc)
    {
        if (arc <= 0f || route.Count == 1)
        {
            return route[0];
        }

        for (var i = 0; i + 1 < route.Count; i++)
        {
            var length = arcs[i + 1] - arcs[i];
            if (arc <= arcs[i + 1] && length > 0f)
            {
                var t = (arc - arcs[i]) / length;
                return new WakePoint(Vector2.Lerp(route[i].At, route[i + 1].At, t), ZAt(route, i, t));
            }
        }

        return route[^1];
    }

    /// <summary>
    /// The spot to open on <paramref name="target"/>, a member of <paramref name="group"/> (see the class): the points from <see cref="WakeReachOptions.SpotMarginMetres"/> short of the group's entry back to <paramref name="windowStart"/>
    /// (the group before it; her place for the first), every <see cref="WakeReachOptions.SpotStepMetres"/>; clear of every disc still asleep (a creature of no earlier group); the farthest from the target within her reach and, when
    /// <see cref="WakeReachOptions.LineClear"/> is read, with a clear line for her bolt; with points in reach but no clear line from any, a spot marked <see cref="WakeSpot.LineBlocked"/>; else the clear point nearest the entry; else none.
    /// </summary>
    private static WakeSpot? Spot(IReadOnlyList<WakePoint> route, float[] arcs, IReadOnlyList<WakeCreature> creatures, HashSet<int> grouped, WakeGroup group, WakeCreature target, float windowStart, WakeReachOptions options)
    {
        var c = CultureInfo.InvariantCulture;
        var her = options.HerRadiusMetres;
        var reach = options.ReachMetres;
        var w = target;
        if (group.EntryArcMetres <= 0f)
        {
            var here = route[0].At;
            var metres = Vector2.Distance(here, w.Centre);
            return new WakeSpot(here, 0f, metres, reach > 0f && metres <= reach, Clear: false, string.Create(c, $"she stands inside its disc already ({metres:0.0} m from it, its disc {group.DiscMetres:0.0} m): the fight opens where she stands"));
        }

        WakeSpot? best = null;
        WakeSpot? nearestClear = null;
        var lined = options.LineClear is null ? null : new List<(WakePoint Point, float Arc, float Metres)>();
        var step = Math.Max(0.05f, options.SpotStepMetres);
        for (var arc = group.EntryArcMetres - options.SpotMarginMetres; ; arc -= step)
        {
            var s = Math.Max(arc, windowStart);
            var p = PointAt(route, arcs, s);
            if (ClearOf(creatures, grouped, group, p, her))
            {
                var metres = Vector2.Distance(p.At, w.Centre);
                var inReach = reach > 0f && metres <= reach;
                nearestClear ??= new WakeSpot(p.At, s, metres, inReach && lined is null, Clear: true, string.Empty);
                if (inReach && lined is not null)
                {
                    lined.Add((p, s, metres)); // its line is swept below, the farthest first
                }
                else if (inReach && (best is not { } b || metres > b.WakerMetres))
                {
                    best = new WakeSpot(p.At, s, metres, InReach: true, Clear: true, string.Empty);
                }
            }

            if (s <= windowStart || arc <= 0f)
            {
                break;
            }
        }

        var lineWhy = string.Empty;
        if (lined is { Count: > 0 })
        {
            // the farthest point in reach whose line her bolt flies clear: the fight-back's shot check refuses the cast from any other
            lined.Sort((a, b) => b.Metres.CompareTo(a.Metres));
            var swept = new List<float>();
            foreach (var (p, arc, metres) in lined)
            {
                if (swept.Exists(a => MathF.Abs(a - arc) < options.LineStepMetres))
                {
                    continue;
                }

                swept.Add(arc);
                if (options.LineClear!(p, target))
                {
                    best = new WakeSpot(p.At, arc, metres, InReach: true, Clear: true, string.Empty);
                    break;
                }
            }

            lineWhy = string.Create(c, $", with a clear line for her bolt ({swept.Count} line(s) swept)");
            if (best is null)
            {
                var near = nearestClear!.Value;
                return near with
                {
                    LineBlocked = true,
                    Why = string.Create(c, $"none: {lined.Count} point(s) of the route are outside every disc still asleep and within her reach {reach:0.0} m, and her bolt has no clear line to it from any ({swept.Count} line(s) swept, one each {options.LineStepMetres:0.#} m at most): no spot to pull from"),
                };
            }
        }

        if (best is { } spot)
        {
            return spot with
            {
                Why = string.Create(c, $"{spot.ArcMetres:0.0} m along the route, {group.EntryArcMetres - spot.ArcMetres:0.0} m short of its disc's edge: outside every disc still asleep, {spot.WakerMetres:0.0} m from it, within her reach {reach:0.0} m{lineWhy}, the farthest such point"),
            };
        }

        if (nearestClear is { } clear)
        {
            return clear with
            {
                Why = reach > 0f
                    ? string.Create(c, $"{clear.ArcMetres:0.0} m along the route: the clear point nearest its disc, {clear.WakerMetres:0.0} m from it, beyond her reach {reach:0.0} m from every clear point: she opens when it comes within reach, else at the disc's edge")
                    : string.Create(c, $"{clear.ArcMetres:0.0} m along the route: the clear point nearest its disc, {clear.WakerMetres:0.0} m from it; her reach is not read: she opens at the disc's edge"),
            };
        }

        return null;
    }

    /// <summary>True when <paramref name="p"/> is outside the disc of every creature that would wake there: one of no earlier group (a member of <paramref name="group"/> counts: standing in a friend's disc wakes the friend first).</summary>
    private static bool ClearOf(IReadOnlyList<WakeCreature> creatures, HashSet<int> grouped, WakeGroup group, WakePoint p, float her)
    {
        for (var i = 0; i < creatures.Count; i++)
        {
            var c = creatures[i];
            if (c.OnHer || !c.Wakes || (grouped.Contains(i) && !InGroup(group, c.Guid)) || !Counts(c.Z, p.Z))
            {
                continue;
            }

            if (Vector2.Distance(p.At, c.Centre) <= c.Disc(her) + WalkAwareness.WallMarginMetres) // her stand keeps the walls' margin: the walk to it, and the walk on from it, may run that far off the route
            {
                return false;
            }
        }

        return true;
    }

    private static bool InGroup(WakeGroup group, uint guid)
    {
        if (group.Waker.Guid == guid)
        {
            return true;
        }

        foreach (var f in group.Friends)
        {
            if (f.Creature.Guid == guid)
            {
                return true;
            }
        }

        return false;
    }

    private static int IndexOf(IReadOnlyList<WakeCreature> creatures, uint guid)
    {
        for (var i = 0; i < creatures.Count; i++)
        {
            if (creatures[i].Guid == guid)
            {
                return i;
            }
        }

        return -1;
    }
}

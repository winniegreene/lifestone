using System.Numerics;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Creatures;
using Lifestone.Data.Animation;
using Lifestone.Data.Dat;
using Lifestone.Data.Physics;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.Objects;
using Lifestone.Data.Physics.Primitives;
using Lifestone.Data.Physics.World;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Grounds.Maps;

/// <summary>
/// What the reach rule asks of a world (<see cref="PackReach"/>): her body, a bolt's clear line and a creature's straight chase. The dungeon maps answer it on the dats offline (<see cref="DatSpotWorld"/>); the live fight answers it on
/// the player's own physics world, with the creatures where the client draws them (<see cref="PhysicsShotCheck.ReachWorld"/>).
/// </summary>
public interface IReachWorld
{
    /// <summary>Her body (the human Setup's sizes).</summary>
    ShotBody Player { get; }

    /// <summary>Whether a war bolt she casts standing at <paramref name="caster"/> flies clear to a creature of <paramref name="wcid"/> standing at <paramref name="target"/> (<see cref="PhysicsShotCheck.Sweep"/>).</summary>
    /// <param name="caster">Her feet.</param>
    /// <param name="target">The creature's feet.</param>
    /// <param name="wcid">The creature's kind.</param>
    bool Clear(in CellFrame caster, in CellFrame target, uint wcid);

    /// <summary>
    /// Whether a creature of <paramref name="wcid"/> woken at <paramref name="from"/> reaches her at <paramref name="to"/>: ACE chases straight at its target (<c>PhysicsObj.MoveToObject</c>, Monster_Navigation.cs:60-130 @95ef426d), gives up past
    /// <c>MaxChaseRange</c> (96 m, Monster_Navigation.cs:21, 244-248) and cancels a move that makes no progress (<c>FailProgressCount</c>, 249-250), so one whose body cannot sweep the straight line to her never arrives
    /// (<see cref="PackReach.Sweep"/>).
    /// </summary>
    /// <param name="from">Its feet, where it stands.</param>
    /// <param name="to">Her feet.</param>
    /// <param name="wcid">Its kind.</param>
    bool Chases(in CellFrame from, in CellFrame to, uint wcid);
}

/// <summary>
/// Rule 1 of the packs as they really reach her (the owner, 2026-11-21; one owner, D139: the dungeon maps and the live fight both call it, neither copies it). A creature is in a pack only when it reaches her: ACE chases straight
/// (<see cref="Sweep"/>), and a kind that attacks from where it stands reaches her wherever its line to her is clear (<see cref="IsRanged"/>).
/// </summary>
public static class PackReach
{
    /// <summary>ACE's <c>MaxChaseRange</c>: a monster farther than this from its target gives up the chase (Monster_Navigation.cs:21, 244-248 @95ef426d).</summary>
    public const float ChaseRangeMetres = 96f;

    /// <summary>Whether a creature of <paramref name="wcid"/> at <paramref name="from"/> reaches her at <paramref name="her"/>: by its straight chase, or, a kind that attacks from range (<paramref name="ranged"/>), by a clear line.</summary>
    /// <param name="world">The world asked.</param>
    /// <param name="from">Its feet.</param>
    /// <param name="her">Her feet.</param>
    /// <param name="wcid">Its kind.</param>
    /// <param name="ranged">Whether its kind attacks from where it stands (<see cref="IsRanged"/>).</param>
    public static bool Reaches(IReachWorld world, in CellFrame from, in CellFrame her, uint wcid, bool ranged)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.Chases(in from, in her, wcid) || (ranged && world.Clear(in her, in from, wcid));
    }

    /// <summary>
    /// Whether a kind attacks from where it stands: it throws its weapon, wields a launcher or has a spell book (the world database's table, <see cref="CreatureTimingFacts"/>), or a ground profile records a ranged attack. ACE turns such
    /// a monster to its target and attacks from range (<c>Monster_Navigation.StartTurn</c>, the <c>IsRanged</c> or in-range magic branch, Monster_Navigation.cs:87-91 @95ef426d).
    /// </summary>
    /// <param name="wcid">The kind.</param>
    public static bool IsRanged(uint wcid)
    {
        var caps = Bestiary.Find(wcid);
        return caps is not null && ((caps.Timing is { } t && (t.Thrown || t.Launcher || t.Spells.Count > 0)) || caps.Offence.Ranged is not null);
    }

    /// <summary>A kind's body: the bestiary's Setup for it at its scale (the world database's, as the server builds it), or null when it does not load.</summary>
    /// <param name="dats">The dats.</param>
    /// <param name="geometry">The geometry library over them.</param>
    /// <param name="wcid">The kind.</param>
    public static ShotBody? BodyOf(DatSet dats, PhysicsGeometryLibrary geometry, uint wcid)
    {
        var facts = Bestiary.Alerting(wcid);
        return facts.SetupId != 0 && PhysicsSetup.Load(dats, facts.SetupId, geometry) is { } loaded ? PhysicsShotCheck.BodyOf(loaded, facts.BodyScale) : null;
    }

    /// <summary>
    /// The chase: its body's sphere (its Setup's physics radius, else its radius, times its scale, centred that high over its feet) swept straight from its feet to where it touches her (her radius and its own short of her feet) by the
    /// bolts' own transition (<see cref="PhysicsWorld.SweepBolt"/>: walls, floors, terrain, statics and doors stop it, creatures do not). A straight sweep climbs no step: a creature that would step up a stair on the line counts as not
    /// reaching her. A body that does not load, or a landblock not attached, counts as reaching her (the safe side).
    /// </summary>
    /// <param name="world">The physics world.</param>
    /// <param name="from">Its feet.</param>
    /// <param name="it">Its body, or null when it does not load.</param>
    /// <param name="to">Her feet.</param>
    /// <param name="player">Her body.</param>
    public static bool Sweep(PhysicsWorld world, in CellFrame from, ShotBody? it, in CellFrame to, in ShotBody player)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (it is not { } body)
        {
            return true;
        }

        var radius = body.PhysicsRadius > 0f ? body.PhysicsRadius : body.Radius;
        var offset = from.GetOffset(to);
        var planar = new Vector2(offset.X, offset.Y).Length();
        var touch = player.Radius + body.Radius;
        if (planar <= touch)
        {
            return true;
        }

        if (planar > ChaseRangeMetres)
        {
            return false;
        }

        // Where it touches her, in her cell's landblock (one landblock, a dungeon's: the maps' own sum; across landblocks, outdoors: back from her feet along the offset).
        var a = from.Frame.Origin;
        var b = to.Frame.Origin;
        var at = from.CellId >> 16 == to.CellId >> 16 ? a + ((b - a) * ((planar - touch) / planar)) : b - (offset * (touch / planar));
        var end = new CellFrame(to.CellId, new AcFrame(at, Quaternion.Identity));
        var sphere = new PhysSphere { Center = new Vector3(0f, 0f, radius), Radius = radius };
        return world.SweepBolt(in from, in end, in sphere).Line != BoltLine.Blocked;
    }
}

/// <summary>Which mixes <see cref="PackTick.Bursts"/> listed.</summary>
public enum BurstMixes
{
    /// <summary>The pack is no larger than the tick brings back at once: the whole pack, one group.</summary>
    Whole,

    /// <summary>Every mix of that many, the target always one of them.</summary>
    Every,

    /// <summary>More mixes than <see cref="PackTick.MostMixes"/>: only those no swap toward a kind at least as hard makes harder.</summary>
    NoHarderSwap,

    /// <summary>More than <see cref="PackTick.MostMixes"/> even of those: the list is cut, and the burst is not judged.</summary>
    Cut,
}

/// <summary>
/// Rule 2 of the packs as they really reach her (the owner, 2026-11-21; one owner, D139): while she holds a place, a slot she kills comes back on its generator's first tick past its delay (<see cref="SpotRanking.Returns"/>), so the ones
/// she kills within one tick come back together, and no more than that. Live, 2026-11-20 and 21 (cache/m7/maps/live-vs-sim.md): one generator of tick 60 s and her 13 to 14 s a kill give 5.
/// </summary>
public static class PackTick
{
    /// <summary>
    /// The most of a pack on her at once while she holds: the count of its quickest kills that fit in <paramref name="tick"/> seconds (her seconds a kill, one at a time), and the one that spills past the tick. A kill of no seconds
    /// known (infinity) never fits. Allocates nothing for an array given in order.
    /// </summary>
    /// <param name="secondsPerKill">Her seconds a kill of each of the pack, quickest first.</param>
    /// <param name="tick">The generator's tick (RegenerationInterval), in seconds.</param>
    public static int Most(ReadOnlySpan<double> secondsPerKill, double tick)
    {
        var (fit, sum) = (0, 0.0);
        while (fit < secondsPerKill.Length && sum + secondsPerKill[fit] <= tick)
        {
            sum += secondsPerKill[fit];
            fit++;
        }

        return fit + 1;
    }

    /// <summary>The most on her at once while she holds when every kill takes <paramref name="secondsPerKill"/> (her measured seconds a kill): <see cref="Most(ReadOnlySpan{double}, double)"/> of a pack of one kind.</summary>
    /// <param name="secondsPerKill">Her seconds a kill.</param>
    /// <param name="tick">The generator's tick, in seconds.</param>
    /// <param name="pack">How many there are to kill (the cap counts no more than the pack holds).</param>
    public static int Most(double secondsPerKill, double tick, int pack)
    {
        var (fit, sum) = (0, 0.0);
        while (fit < pack && sum + secondsPerKill <= tick)
        {
            sum += secondsPerKill;
            fit++;
        }

        return fit + 1;
    }

    /// <summary>
    /// The most mixes <see cref="Bursts"/> lists for one pack. Up to it every mix is listed; past it only the mixes no swap makes harder, and past it again the burst is not judged, and the caller counts it as not safe
    /// (<c>TODO(maps-burst-mixes)</c>). It is a bound on the work, not a game fact: each mix the simulator has not fought is one more fight-sim pack.
    /// </summary>
    public const int MostMixes = 64;

    /// <summary>
    /// The packs that can be on her at once while she holds (<paramref name="pack"/>, the slot she shoots <paramref name="target"/> among them). When the pack is no larger than <see cref="Most(ReadOnlySpan{double}, double)"/>, it is
    /// the whole pack. Otherwise it is the mixes of that many, the target always one of them: one for each distinct mix of kinds (<paramref name="kindOf"/>), each kind's members taken in <paramref name="order"/>.
    /// <list type="bullet">
    /// <item>Which of the pack come back together depends on which she killed in one tick, so any mix of that many can be on her at once, and the place is safe only when the worst of them is.</item>
    /// <item>Every mix is listed when there are at most <see cref="MostMixes"/> (<paramref name="how"/> <see cref="BurstMixes.Every"/>).</item>
    /// <item>Past that, only the mixes no swap makes harder (<see cref="BurstMixes.NoHarderSwap"/>). A kind counts as at least as hard as another when its one-kind death figure (<paramref name="figures"/>) is at least the other's
    /// at every count, and a swap toward it is taken to leave the mix at least as hard. That is an assumption, not a measure: on 2026-11-22 the Shadow statue's morning figures were above the Grievver's afternoon ones at every
    /// count, yet Grievver + Shadow + Virindi was fought at 1.5% deaths and Shadow + Shadow + Virindi at 1.0%. Kinds whose figures cross are both kept; kinds of the same figures count the one first in <paramref name="order"/> as
    /// the harder.</item>
    /// <item>Past <see cref="MostMixes"/> again, the list is cut (<see cref="BurstMixes.Cut"/>).</item>
    /// <item>The rule this replaced judged the one mix of the hardest by each kind's figure at that count. On 2026-11-22 it judged the Colossus Foundry's Shadow statues against Shadow + Shadow + Virindi (1.0% deaths, safe),
    /// when Grievver + Shadow + Virindi could come (1.5%, not safe). A lower Shadow figure then changed its pick (docs/session.md section 179).</item>
    /// </list>
    /// </summary>
    /// <typeparam name="T">A pack member.</typeparam>
    /// <typeparam name="TKind">A member's kind: members of one kind are interchangeable to a pack's verdict.</typeparam>
    /// <param name="pack">The pack.</param>
    /// <param name="target">The one she shoots.</param>
    /// <param name="tick">The generator's tick, in seconds.</param>
    /// <param name="secondsPerKill">Her seconds a kill of a member (infinity when not known).</param>
    /// <param name="kindOf">A member's kind.</param>
    /// <param name="figures">A kind's one-kind death figure with one to n of it on her (empty when not known: then it is compared with no other kind).</param>
    /// <param name="order">The order a kind's members are taken in, and the tie order of kinds by their first member.</param>
    /// <param name="how">Which mixes the list holds.</param>
    public static IReadOnlyList<IReadOnlyCollection<T>> Bursts<T, TKind>(IReadOnlyCollection<T> pack, T target, double tick, Func<T, double> secondsPerKill, Func<T, TKind> kindOf, Func<TKind, IReadOnlyList<double>> figures,
        Comparison<T> order, out BurstMixes how)
        where TKind : notnull
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(secondsPerKill);
        ArgumentNullException.ThrowIfNull(kindOf);
        ArgumentNullException.ThrowIfNull(figures);
        ArgumentNullException.ThrowIfNull(order);
        how = BurstMixes.Whole;
        var seconds = pack.Select(secondsPerKill).Order().ToArray();
        var most = Most(seconds, tick);
        if (pack.Count <= most)
        {
            return [pack];
        }

        var comparer = EqualityComparer<T>.Default;
        var rest = pack.Where(m => !comparer.Equals(m, target)).ToList();
        rest.Sort(order);

        // The kinds harder first (by the sum of their figures, ties by their first member): a kind at least as hard as another always comes before it, so a mix's swaps are all toward kinds already counted.
        var kinds = rest.GroupBy(kindOf).Select(g => (Members: g.ToArray(), Figures: figures(g.Key))).ToList();
        kinds.Sort((a, b) => a.Figures.Sum().CompareTo(b.Figures.Sum()) is var c && c != 0 ? -c : order(a.Members[0], b.Members[0]));
        var every = Mixes(kinds.Select(k => k.Members.Length).ToArray(), most - 1) <= MostMixes;
        var harder = kinds.Select((k, j) => every ? Array.Empty<int>() : Enumerable.Range(0, j).Where(i => AtLeastAsHard(kinds[i].Figures, k.Figures)).ToArray()).ToArray();
        var take = new int[kinds.Count];
        var groups = new List<IReadOnlyCollection<T>>();
        var cut = false;
        Mix(0, most - 1);
        how = cut ? BurstMixes.Cut : every ? BurstMixes.Every : BurstMixes.NoHarderSwap;
        return groups;

        // Every count of each kind that makes up the rest of the group (most - 1 beside the target; the rest holds at least that many, since the pack is larger than most). Past MostMixes, a kind is used only when every kind at
        // least as hard is used to the last: otherwise swapping toward that kind is taken to leave a mix at least as hard, listed on its own.
        void Mix(int kind, int left)
        {
            if (cut)
            {
                return;
            }

            if (kind == kinds.Count)
            {
                if (left == 0)
                {
                    if (groups.Count == MostMixes)
                    {
                        cut = true;
                        return;
                    }

                    groups.Add([target, .. kinds.SelectMany((k, i) => k.Members.Take(take[i]))]);
                }

                return;
            }

            var usable = harder[kind].All(i => take[i] == kinds[i].Members.Length);
            for (var n = usable ? Math.Min(left, kinds[kind].Members.Length) : 0; n >= 0; n--)
            {
                take[kind] = n;
                Mix(kind + 1, left - n);
            }
        }
    }

    /// <summary>The count of mixes of <paramref name="left"/> from kinds of <paramref name="counts"/> members each, counted no further than one past <see cref="MostMixes"/>.</summary>
    private static int Mixes(int[] counts, int left)
    {
        // ways[l]: the mixes of l from the kinds so far, each kind adding 0 to its count.
        var ways = new long[left + 1];
        ways[0] = 1;
        foreach (var count in counts)
        {
            var next = new long[left + 1];
            for (var l = 0; l <= left; l++)
            {
                for (var n = 0; n <= Math.Min(count, l); n++)
                {
                    next[l] = Math.Min(next[l] + ways[l - n], MostMixes + 1);
                }
            }

            ways = next;
        }

        return (int)ways[left];
    }

    /// <summary>Whether a kind of <paramref name="a"/>'s figures is at least as hard as one of <paramref name="b"/>'s: as long, not empty, and at least as high at every count.</summary>
    private static bool AtLeastAsHard(IReadOnlyList<double> a, IReadOnlyList<double> b)
    {
        if (a.Count == 0 || a.Count != b.Count)
        {
            return false;
        }

        for (var i = 0; i < a.Count; i++)
        {
            if (a[i] < b[i])
            {
                return false;
            }
        }

        return true;
    }
}

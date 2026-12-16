using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.World;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Threat;

/// <summary>Which rule says how far a creature's kind can strike from (<see cref="AttackerResolution.BlowReachOf"/>).</summary>
public enum BlowReach : byte
{
    /// <summary>A melee blow: <see cref="AttackerResolution.MeleeBlowMetres"/>.</summary>
    Melee,

    /// <summary>A thrown weapon whose range a ground profile records (<see cref="Grounds.GroundRanged.RangeMetres"/>, through the bestiary).</summary>
    RecordedThrow,

    /// <summary>A thrown weapon or a launcher by the world database's creature table, its range not recorded: ACE's cap, <see cref="AttackerResolution.AceMissileRangeCapMetres"/>.</summary>
    MissileCap,
}

/// <summary>How <see cref="AttackerResolution.Resolve"/> found the creature a notice names, or why it found none.</summary>
public enum AttackerFound : byte
{
    /// <summary>None: no living creature of the name is in the object table.</summary>
    Unseen,

    /// <summary>None: the nearest living creature of the name is one the caller set aside (a creature it killed, or dropped).</summary>
    SetAside,

    /// <summary>None: a blow notice whose nearest creature of the name stands past where its kind's blow comes from, with other creatures of the name living.</summary>
    OutOfReach,

    /// <summary>The creature whose swing order named her within <see cref="AttackerResolution.SwingBlowSeconds"/>.</summary>
    Swing,

    /// <summary>The nearest living creature of the name: a spell line's caster, or a blow's within its kind's reach.</summary>
    Nearest,

    /// <summary>The only living creature of the name, whatever its record says of where it stands.</summary>
    OnlyBearer,
}

/// <summary>What <see cref="AttackerResolution.Resolve"/> found.</summary>
/// <param name="How">How the creature was found, or why none was.</param>
/// <param name="Guid">The creature, or 0 when none was found.</param>
/// <param name="Nearest">The nearest living creature of the name, or 0 when none lives (set for every kind of answer but a swing order).</param>
/// <param name="Away">The nearest creature's distance from her where the session draws it, infinity when it has no position; NaN for a swing order and for a spell line (not measured).</param>
/// <param name="Reach">The farthest a blow of the nearest creature's kind can come from (NaN when not measured).</param>
/// <param name="Rule">Which rule gave <paramref name="Reach"/>.</param>
public readonly record struct ResolvedAttacker(AttackerFound How, uint Guid, uint Nearest, double Away, double Reach, BlowReach Rule)
{
    /// <summary>True when a creature was found.</summary>
    public bool Found => How is AttackerFound.Swing or AttackerFound.Nearest or AttackerFound.OnlyBearer;
}

/// <summary>The swing orders a caller holds, read by <see cref="AttackerResolution.Resolve"/> without copying them (a caller wraps its own list in a struct that implements this).</summary>
public interface ISwingSource
{
    /// <summary>How many records the caller holds.</summary>
    int Count { get; }

    /// <summary>The record number <paramref name="index"/>: a creature's guid, its name and the session time of its last swing order that named her (negative infinity or NaN: none).</summary>
    /// <param name="index">The record's number, below <see cref="Count"/>.</param>
    /// <param name="guid">The creature.</param>
    /// <param name="name">Its name.</param>
    /// <param name="at">The session time of its last swing order.</param>
    void Read(int index, out uint guid, out string name, out double at);
}

/// <summary>
/// The one rule that gives a creature to a notice. The server's damage and evasion notices and a creature's spell lines name their attacker by name alone, so a reader that wants to know WHICH creature attacked her resolves
/// the notice here (docs/automation-engine.md, E2). The threat board does it for every notice it hears (<see cref="ThreatBoard"/>) and so does the fight's self-defence list (<c>FightScenario.NoteAttacker</c>); there is no
/// second copy of the rule. A pure function of the session's objects, her place, the notice and the caller's swing orders: it logs nothing and allocates nothing.
/// </summary>
/// <remarks>
/// <para><b>The rule.</b> A blow notice (damage or evasion) is its swinger's when a swing order of that name named her within <see cref="SwingBlowSeconds"/> (ACE <c>Monster_Melee.cs</c> <c>DoSwingMotion</c>: a motion
/// with StickToObject and her guid, the swing before the strike by one attack animation). Else it is the nearest living creature of the name, and only when that creature can have struck her: it stands within its kind's
/// reach (<see cref="BlowReachOf"/>), or it is the only living creature of the name (the notice names its attacker, so the name is its identity wherever its record stands). Else the hitter is not known and nothing is pinned
/// by the name: a long run's Tusker Slaves stuck 9.6 to 32.7 m off on ledges and lower floors were taken for the hitter by their name while the Slaves at her went on striking. A spell line is the nearest living creature
/// of the name (a caster strikes from its spell's range). A creature the caller set aside is never the answer, and is not replaced by the next one of the name.</para>
/// </remarks>
public static class AttackerResolution
{
    /// <summary>
    /// How long after a creature's swing order a blow notice of its name is taken for its blow (Lifestone's own: a swing's strikes land within its animation; the notice follows the swing by 0.13 to 0.15 s in a Dora log read
    /// with <c>tools\threat-shadow-report.ps1</c>).
    /// </summary>
    public const double SwingBlowSeconds = 3;

    /// <summary>
    /// A blow from a creature that stands farther than this from her, in metres, did not come from a melee swing (Lifestone's own: a melee blow lands from the two bodies' radii plus ACE's 0.75 m,
    /// <c>Monster_Navigation.cs:28</c>, which 4 m covers for a large creature).
    /// </summary>
    public const double MeleeBlowMetres = 4;

    /// <summary>
    /// ACE's <c>MissileRangeCap</c>, the farthest a creature's missile flies: 85 yards over ACE's <c>MetersToYards</c> 1.094 (<c>Creature_Missile.cs:402-403</c>, applied in <c>GetMaxMissileRange</c> :406-416 @95ef426d), 77.7 m.
    /// </summary>
    public const double AceMissileRangeCapMetres = 85.0 / 1.094;

    /// <summary>The farthest a blow of <paramref name="o"/>'s kind can come from, in metres, and the rule that says so. One read of the bestiary (a dictionary read once it is loaded).</summary>
    /// <param name="o">The creature.</param>
    /// <param name="rule">Which rule gave the reach.</param>
    public static double BlowReachOf(WorldObject o, out BlowReach rule)
    {
        ArgumentNullException.ThrowIfNull(o);
        var kind = Bestiary.Find(o.Weenie.WeenieClassId);
        if (kind?.Offence.Ranged is { Spell: false, RangeMetres: > 0 } thrown)
        {
            rule = BlowReach.RecordedThrow;
            return Math.Max(MeleeBlowMetres, thrown.RangeMetres);
        }

        if (kind?.Timing is { } timing && (timing.Thrown || timing.Launcher))
        {
            rule = BlowReach.MissileCap;
            return AceMissileRangeCapMetres;
        }

        rule = BlowReach.Melee;
        return MeleeBlowMetres;
    }

    /// <summary>The creature a notice of <paramref name="name"/> names, by the rule in the class's remarks.</summary>
    /// <typeparam name="TSwings">The caller's swing orders.</typeparam>
    /// <param name="session">The session: its objects, where it draws them, her guid and the clock.</param>
    /// <param name="mage">Where she stands (the server's position).</param>
    /// <param name="name">The attacker's name, as the notice names it.</param>
    /// <param name="blow">True for a damage or evasion notice (a melee or missile blow); false for a spell line.</param>
    /// <param name="swings">The caller's swing orders.</param>
    /// <param name="setAside">The creatures the caller has set aside, or null for none.</param>
    public static ResolvedAttacker Resolve<TSwings>(IGameSessionView session, in CellFrame mage, string name, bool blow, in TSwings swings, Func<uint, bool>? setAside = null)
        where TSwings : struct, ISwingSource
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(name);
        if (blow && LatestSwinger(in swings, name, session.Clock.Now) is var swinger and not 0)
        {
            return new ResolvedAttacker(AttackerFound.Swing, swinger, swinger, double.NaN, double.NaN, BlowReach.Melee);
        }

        var objects = session.State.Objects;
        var self = session.State.Self.Guid;
        var live = session.Live;
        if (!objects.NearestLivingCreatureNamed(name, in mage, self, out var nearest, live))
        {
            return new ResolvedAttacker(AttackerFound.Unseen, 0, 0, double.NaN, double.NaN, BlowReach.Melee);
        }

        if (setAside is not null && setAside(nearest))
        {
            return new ResolvedAttacker(AttackerFound.SetAside, 0, nearest, double.NaN, double.NaN, BlowReach.Melee);
        }

        if (!blow)
        {
            return new ResolvedAttacker(AttackerFound.Nearest, nearest, nearest, double.NaN, double.NaN, BlowReach.Melee);
        }

        if (!objects.TryGet(nearest, out var o))
        {
            return new ResolvedAttacker(AttackerFound.Unseen, 0, 0, double.NaN, double.NaN, BlowReach.Melee);
        }

        var reach = BlowReachOf(o, out var rule);
        var away = live.At(o) is { } it ? it.ToGlobal().DistanceTo(mage.ToGlobal()) : double.PositiveInfinity;
        if (away <= reach)
        {
            return new ResolvedAttacker(AttackerFound.Nearest, nearest, nearest, away, reach, rule);
        }

        return objects.LivingCreaturesNamed(name, self, live) == 1
            ? new ResolvedAttacker(AttackerFound.OnlyBearer, nearest, nearest, away, reach, rule)
            : new ResolvedAttacker(AttackerFound.OutOfReach, 0, nearest, away, reach, rule);
    }

    /// <summary>The creature of <paramref name="name"/> whose swing order came last, within <see cref="SwingBlowSeconds"/> of <paramref name="now"/>; 0 when none did. Of two swings at one time the first held wins.</summary>
    private static uint LatestSwinger<TSwings>(in TSwings swings, string name, double now)
        where TSwings : struct, ISwingSource
    {
        var (best, bestAt) = (0u, double.NegativeInfinity);
        for (var i = 0; i < swings.Count; i++)
        {
            swings.Read(i, out var guid, out var named, out var at);
            if (now - at <= SwingBlowSeconds && string.Equals(named, name, StringComparison.Ordinal) && (best == 0 || at > bestAt))
            {
                (best, bestAt) = (guid, at);
            }
        }

        return best;
    }
}

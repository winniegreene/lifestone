using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Animation;
using Lifestone.Data.Dat;

namespace Lifestone.Client.Session.Fighter;

/// <summary>A swing's animation as the dats hold it.</summary>
/// <param name="Motion">The motion command.</param>
/// <param name="AttackType">The attack type ACE strikes with, one of its AttackType bits.</param>
/// <param name="Seconds">Its length at speed 1.</param>
/// <param name="Strikes">Where in it each strike falls, 0 to 1.</param>
public sealed record SwingMotion(uint Motion, uint AttackType, double Seconds, IReadOnlyList<double> Strikes);

/// <summary>The swings of a player's body, read from the user's dats and kept a dat set: what ACE starts for a height and a power (<c>Player_Melee.GetSwingAnimation</c> @95ef426d).</summary>
public sealed class SwingMotions
{
    /// <summary>The human body's motion table and every player's combat table (SELECT value FROM weenie_properties_d_i_d WHERE object_Id=1 AND type IN (2, 4): MotionTable, CombatTable).</summary>
    public const uint MotionTable = 0x09000001, CombatTable = 0x30000000;

    /// <summary>The power under which a second swing of the table is the one ACE starts: of a weapon that does not both thrust and slash, and of one that does.</summary>
    private const float SecondSwing = 0.33f, SecondSwingOfBoth = 0.66f;

    // ACE's AttackType: Thrust 0x2, Slash 0x4, DoubleSlash 0x20, TripleSlash 0x40, DoubleThrust 0x80, TripleThrust 0x100. DoubleSlash alone counts as both (WorldObject_Weapon.IsThrustSlash)
    private static readonly uint[] ThrustsAndSlashes = [0x6, 0xA0, 0x140, 0x20];

    private static readonly ConditionalWeakTable<DatSet, SwingMotions> ByDats = [];

    private readonly AttackTimings.Dats _dats;
    private readonly ConcurrentDictionary<(uint Stance, AttackHeight Height, uint AttackType, float Power), SwingMotion?> _known = new();

    private SwingMotions(AttackTimings.Dats dats) => _dats = dats;

    /// <summary>The swings of <paramref name="dats"/>, or null without dats: no swing's length is known then.</summary>
    public static SwingMotions? For(DatSet? dats) => dats is null ? null : ByDats.GetValue(dats, d =>
    {
        var source = new DatAnimationSource(d);
        return new SwingMotions(new AttackTimings.Dats(source.GetMotionTable, source.GetAnimation, source.GetCombatTable));
    });

    /// <summary>
    /// The swing of a weapon of <paramref name="attackType"/> (its AttackType bits) in <paramref name="stance"/>, or null when the tables hold none that strikes. ACE takes the maneuver's first motion, or its second at a
    /// low power.
    /// </summary>
    public SwingMotion? Of(uint stance, AttackHeight height, uint attackType, float power) =>
        _known.GetOrAdd((stance, height, attackType, power), key => Read(key.Stance, key.Height, key.AttackType, key.Power));

    private SwingMotion? Read(uint stance, AttackHeight height, uint weapon, float power)
    {
        if (_dats.Motion(MotionTable) is not { } table || _dats.Combat(CombatTable) is not { } combat)
        {
            return null;
        }

        var type = AttackTimings.WeaponAttackType(weapon, stance, power);
        var motions = combat.Maneuvers(stance, (uint)height, type);
        if (motions.Count == 0)
        {
            return null;
        }

        var second = Array.Exists(ThrustsAndSlashes, both => (weapon & both) == both) ? SecondSwingOfBoth : SecondSwing;
        var motion = motions.Count > 1 && power < second ? motions[1] : motions[0];
        var strikes = AttackTimings.AttackFrameTimes(table, _dats, stance, motion);
        return strikes.Count == 0 ? null : new SwingMotion(motion, type, AttackTimings.Length(table, _dats, stance, AttackTimings.DefaultOf(table, stance), motion), strikes);
    }
}

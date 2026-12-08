using System.Numerics;
using DatReaderWriter.Enums;
using Lifestone.Client.Session.Actions.Trackers;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Magic;
using Lifestone.Data.World;

namespace Lifestone.Client.Tests.Session;

/// <summary>
/// M6 sprint (docs/session.md section 150, <c>m6-own-bolt-aim</c>): a targeted projectile is judged by ACE's own aim from where it was made. ACE spawns her bolt at her server position plus the spell's offset turned toward
/// the target and aims it from that spawn at the target (<c>LaunchSpellProjectiles</c>, WorldObject_Magic.cs 1784-1792; <c>CalculateProjectileVelocity</c>, 1709-1756 @95ef426d). The old test, "away from her recorded place",
/// refused 191 of her projectiles over runs 5, 6, 9 and 11, 181 of them with her own damage, resist or kill line within 0.1 s of the create.
/// </summary>
public sealed class OwnBoltAimTests
{
    private const uint FlameBolt = 102;
    private const uint Target = 0x80000123;
    private const uint Own = 0x80000777;
    private const uint Cell = 0x860201AD;

    private static CellFrame At(float x, float y, float z = 30) => CellFrame.FromWire(Cell, new Vector3(x, y, z), 1, 0, 0, 0);

    [Fact]
    public void Her_bolt_made_past_a_target_at_point_blank_flies_back_through_it_and_is_hers_M6_sprint()
    {
        // The target 0.7 m off; ACE's spawn a metre ahead of her, past it; the velocity from the spawn to the target points back at her.
        var refusal = CastTracker.RefuseProjectile(At(10, 20), At(10, 21), new Vector3(0, -15, 0), At(10, 20.7f), null, null);

        Assert.Null(refusal);
    }

    [Fact]
    public void Run_11_at_15_07_00_her_landed_Ilservians_Flame_is_hers_by_the_aim_from_its_origin_M6_sprint()
    {
        // The live numbers: the projectile's create (0x80003822 at <69.984924, -125.740036, 1.3240386>, velocity <-5.2709274, -13.823563, 2.475165>), her recorded place [70.2 -126.2 0.0] (15:06:59.836) and the Tusker Guard's
        // last report 0.7 m from her at a heading of 200.9 degrees (15:07:00.036). "You burn Tusker Guard for 149 points with Ilservian's Flame." came 1 ms before the create.
        var player = At(70.2f, -126.2f, 0f);
        var heading = 200.9 * Math.PI / 180.0;
        var target = At(70.2f + (float)(0.7 * Math.Sin(heading)), -126.2f + (float)(0.7 * Math.Cos(heading)), 0f);

        var refusal = CastTracker.RefuseProjectile(player, At(69.984924f, -125.740036f, 1.3240386f), new Vector3(-5.2709274f, -13.823563f, 2.475165f), target, 0x0200040D, 0x0200040D);

        Assert.Null(refusal);
    }

    [Fact]
    public void A_creature_bolt_aimed_at_her_is_refused_though_her_target_stands_beyond_her_M6_sprint()
    {
        // The creature 4 m north of her, its bolt made 3 m north and aimed at her; her target 10 m south of her and a metre east.
        var refusal = CastTracker.RefuseProjectile(At(10, 20), At(10, 23), new Vector3(0, -15, 0), At(11, 10), null, null);

        Assert.NotNull(refusal);
        Assert.Contains("it flies at the player, not at her target", refusal, StringComparison.Ordinal);
    }

    [Fact]
    public void A_bolt_that_flies_away_from_her_target_is_refused_as_before_M6_sprint()
    {
        var refusal = CastTracker.RefuseProjectile(At(10, 20), At(10, 21), new Vector3(0, 20, 0), At(40, 20), null, null);

        Assert.NotNull(refusal);
        Assert.Contains("degrees off the aim (the target, from where it was made)", refusal, StringComparison.Ordinal);
    }

    [Fact]
    public void A_bolt_made_on_its_target_is_hers_whatever_its_heading_reads_M6_sprint()
    {
        Assert.Null(CastTracker.RefuseProjectile(At(10, 20), At(10, 20.95f), new Vector3(15, 0, 0), At(10.05f, 21), null, null));
    }

    [Fact]
    public void An_untargeted_cast_keeps_the_heading_test_M6_sprint()
    {
        // ACE launches an untargeted cast along her heading (WorldObject_Magic.cs 1703-1707): a missile flying at her is not hers.
        Assert.Contains("flies toward the player", CastTracker.RefuseProjectile(At(10, 20), At(10, 24), new Vector3(0, -20, 0), null, null, null), StringComparison.Ordinal);
    }

    /// <summary>
    /// The r6 replay (2026-12-07 10:44:40.878 to 10:44:41.894 UTC, action #3250): her Flame Bolt III at a Male Tusker stuck to her, its report sent 9.9 s before (10:44:31.014), 1.4 m from her. ACE made her bolt 0x800082F4 at
    /// &lt;49.977554, -98.317535&gt; with velocity &lt;5.7963524, -13.759228, 1.4442785&gt;, her at [49.8 -97.8], the report at [51.0 -98.4]; the kill came 83 ms later and the UseDone 0 at 41.894. Here the same geometry
    /// shifted onto the rig's player at [10 20]. Before, it was refused "61 degrees off the aim" and the cast ended "without a projectile", which the fight booked as its second wasted cast and a drop.
    /// </summary>
    [Fact]
    public void The_r6_bolt_made_beside_her_on_her_launch_line_is_hers_though_its_targets_report_is_stale()
    {
        var (dx, dy) = (10f - 49.8f, 20f - -97.8f);
        var r = new WorldActionRig();
        r.CombatModeIs(CombatModes.Magic);
        r.Spells(WorldActionRig.Spell(FlameBolt, SpellType.Projectile, SpellFlags.Projectile));
        r.Create(Target, 51.0f + dx, missile: false, y: -98.4f + dy);
        r.Tick();
        var cast = r.Api.Cast(FlameBolt, Target, ActionSource.Ui);
        r.Tick();

        r.Create(Own, 49.977554f + dx, velocity: new Vector3(5.7963524f, -13.759228f, 1.4442785f), y: -98.317535f + dy);
        r.Tick();
        r.UseDone();
        r.Tick();

        Assert.Equal(ActionOutcomeKind.Confirmed, cast.Outcome!.Value.Kind);
        Assert.Contains("projectile 0x80000777 created", cast.Outcome.Value.Detail, StringComparison.Ordinal);
        Assert.Contains("degrees of the line from the player through its origin, ACE's launch line (its heading reads 6", cast.Outcome.Value.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Near_her_target_a_bolt_on_neither_line_and_a_creatures_bolt_at_her_are_refused_M6_sprint()
    {
        // Her target 1 m east; a missile made 0.6 m north of her flying west: off the target and off her launch line.
        Assert.Contains("90 off the line from the player through its origin", CastTracker.RefuseProjectile(At(10, 20), At(10, 20.6f), new Vector3(-15, 0, 0), At(11, 20), null, null), StringComparison.Ordinal);

        // Her target 1.5 m north casts at her: its bolt made 0.5 m in front of it flies south, at her, 180 degrees off both lines.
        Assert.Contains("180 off the line from the player through its origin", CastTracker.RefuseProjectile(At(10, 20), At(10, 21), new Vector3(0, -15, 0), At(10, 21.5f), null, null), StringComparison.Ordinal);
    }

    [Fact]
    public void A_cast_at_a_point_blank_target_is_confirmed_by_her_own_bolt_flying_back_through_it_M6_sprint()
    {
        var r = new WorldActionRig();
        r.CombatModeIs(CombatModes.Magic);
        r.Spells(WorldActionRig.Spell(FlameBolt, SpellType.Projectile, SpellFlags.Projectile));
        r.Create(Target, 10, missile: false, y: 20.7f); // the target 0.7 m north of her (the rig's player stands at [10 20])
        r.Tick();
        var cast = r.Api.Cast(FlameBolt, Target, ActionSource.Ui);
        r.Tick();

        r.Create(Own, 10, velocity: new Vector3(0, -15, 0), y: 21); // made a metre ahead, past the target, aimed back at it
        r.Tick();

        Assert.Equal(ActionOutcomeKind.Confirmed, cast.Outcome!.Value.Kind);
        Assert.Contains("0x80000777", cast.Outcome.Value.Detail, StringComparison.Ordinal);
    }
}

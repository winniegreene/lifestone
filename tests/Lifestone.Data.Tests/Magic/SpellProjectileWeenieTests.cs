using Lifestone.Data.Magic;

namespace Lifestone.Data.Tests.Magic;

/// <summary>
/// M6 sprint (docs/session.md section 150, <c>m6-shot-no-setup</c>): a spell's projectile is its weenie's. ACE launches <c>spell.Wcid</c> (<c>WorldObject_Magic.LaunchSpellProjectiles</c>, WorldObject_Magic.cs 1774 @95ef426d),
/// so the extract maps every spell of the world's table <c>spell</c> with a wcid to that weenie (read-only SELECTs, 2026-11-21: 792 spells, 131 weenies). Before, only the 13 showcase rows were read, and the shot check
/// answered "no projectile Setup" for Flame Bolt III to V and Ilservian's Flame: 673, 2,513, 541 and 1,224 times in runs 5, 6, 10 and 11.
/// </summary>
public sealed class SpellProjectileWeenieTests
{
    private static AceWorldExtract World => _world ??= AceWorldExtract.Load();

    private static AceWorldExtract? _world;

    [Theory]
    [InlineData(82u, 1499u, 0x0200040Du, 15f)] // Flame Bolt III: the run 5 and 6 bolt the check never ran for
    [InlineData(83u, 1499u, 0x0200040Du, 15f)] // Flame Bolt IV
    [InlineData(84u, 1499u, 0x0200040Du, 15f)] // Flame Bolt V
    [InlineData(2128u, 1499u, 0x0200040Du, 15f)] // Ilservian's Flame: runs 10 and 11
    [InlineData(1801u, 7263u, 0x0200040Du, 45f)] // Flame Streak VI
    [InlineData(146u, 1499u, 0x0200040Du, 15f)] // Flame Volley VI
    [InlineData(2136u, 1503u, 0x020003F4u, 15f)] // Icy Torment, the cold line's VII
    public void A_spell_outside_the_showcase_rows_has_its_weenies_projectile_M6_sprint(uint spell, uint wcid, uint setup, float speed)
    {
        Assert.True(World.TryGetSpellProjectile(spell, out var weenie), $"spell {spell} launches a weenie");
        Assert.Equal(wcid, weenie.Wcid);
        Assert.Equal(setup, weenie.SetupId);
        Assert.Equal(speed, weenie.MaximumVelocity);
    }

    [Fact]
    public void A_spell_that_launches_nothing_has_no_projectile_M6_sprint()
    {
        Assert.False(World.TryGetSpellProjectile(2328, out _)); // Vitality Siphon, a drain
        Assert.False(World.TryGetSpellProjectile(2073, out _)); // Adja's Intervention, a heal
    }

    [Fact]
    public void Every_showcase_row_agrees_with_its_spells_weenie_M6_sprint()
    {
        Assert.Equal(792, World.SpellProjectileWeenies.Count);
        Assert.Equal(131, World.ProjectileWeenies.Count);
        foreach (var row in World.Projectiles)
        {
            Assert.Equal(row.Wcid, World.SpellProjectileWeenies[row.SpellId]);
            var weenie = World.ProjectileWeenies[row.Wcid];
            Assert.Equal(row.SetupId, weenie.SetupId);
            Assert.Equal(row.DefaultScale, weenie.DefaultScale);
            Assert.Equal(row.MaximumVelocity, weenie.MaximumVelocity);
        }

        Assert.All(World.SpellProjectileWeenies.Values, wcid => Assert.True(World.ProjectileWeenies.ContainsKey(wcid), $"weenie {wcid} is listed"));
    }
}

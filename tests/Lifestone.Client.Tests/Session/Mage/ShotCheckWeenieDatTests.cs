using Lifestone.Client.Session.Casting;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.Tests;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// M6 sprint (docs/session.md section 150, <c>m6-shot-no-setup</c>): the shot check runs for her own bolts. Runs 10 and 11 cast Ilservian's Flame (2128) and every check before it answered NotChecked, "spell 2128 has no projectile
/// Setup in the world extract" (541 and 1,224 times); runs 5 and 6 the same for Flame Bolt III to V (673 and 2,513). The check now reads the spell's weenie (1499, Setup 0x0200040D: the world's <c>spell</c> and
/// <c>weenie_properties_d_i_d</c> rows, read-only SELECT 2026-11-21). On the real dats, over the scripted fight's den.
/// </summary>
public sealed class ShotCheckWeenieDatTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    [RequiresDatsTheory]
    [InlineData(2128u)] // Ilservian's Flame
    [InlineData(84u)] // Flame Bolt V
    [InlineData(83u)] // Flame Bolt IV
    [InlineData(82u)] // Flame Bolt III
    public void The_shot_check_reads_the_bolts_weenie_and_runs_for_her_own_bolts_M6_sprint(uint spell)
    {
        var world = new PhysicsWorld();
        world.Attach(new LandblockCollisionBuilder(fixture.Dats).Build(new LandblockCoord(1, 5)));
        var r = new FightManaTests.Rig(mana: 400, stamina: 200);
        var tusker = r.AddTusker();
        var check = new PhysicsShotCheck(() => world, fixture.Dats);

        var verdict = check.Check(r.View, spell, tusker);

        Assert.DoesNotContain("m6-shot-no-setup", verdict.Why, StringComparison.Ordinal);
        Assert.DoesNotContain("touching", verdict.Why, StringComparison.Ordinal); // 20 m apart: the sweep itself answered
    }
}

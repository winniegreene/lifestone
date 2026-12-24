using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Tests;

namespace Lifestone.Client.Tests.Session.Fighter;

/// <summary>What stands between a blow and him, read from the live state of <see cref="SwingRig.IsWhole"/>, against <c>tools/fight-sim.ps1 her</c> and <c>matchup</c> for him at the level (ACE's own GetShieldMod).</summary>
public sealed class SwingDefenceTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const double Now = 1000;

    [RequiresDatsTheory] // level; his Melee and Missile Defense in a fight; what his shield lets through of slash, pierce, bludgeon, cold, fire, acid and electric
    [InlineData(12, 227, 90, 0.769, 0.806, 0.735, 0.847, 0.847, 0.769, 0.847)]
    [InlineData(35, 361, 116, 0.299, 0.316, 0.316, 0.442, 0.442, 0.442, 0.442)]
    public void His_defences_and_his_shield_are_the_servers(int level, double melee, double missile, params double[] shield)
    {
        var rig = new SwingRig(fixture.Dats);
        rig.IsWhole(level, staminaRanks: false); // the sheet the figures are from

        var his = DefenceRead.Of(rig.State);

        Assert.Equal((melee, missile), (his.Melee, his.Missile));
        Assert.Equal(shield, Enumerable.Range(0, 7).Select(i => Math.Round(Shield(SwingDefence.ShieldLevel(rig.State, 1u << i, Now, bare: false)), 3)));
        Assert.Equal(0, SwingDefence.ShieldLevel(new SwingRig(fixture.Dats).State, 1, Now, bare: false)); // none in his hand
    }

    [RequiresDatsFact]
    public void At_no_stamina_he_has_only_his_magic_defence()
    {
        var rig = new SwingRig(fixture.Dats);
        rig.IsWhole(12, stamina: 0);

        Assert.Equal(new DefenceRead(0, 0, 82), DefenceRead.Of(rig.State));
    }

    [RequiresDatsTheory] // Player.OnEvade: Endurance 31 and 95; only a trained defence spares it, and his Missile Defense is not
    [InlineData(12, 0)]
    [InlineData(35, 0.093)]
    public void His_endurance_spares_an_evade(int level, double spared)
    {
        var rig = new SwingRig(fixture.Dats);
        rig.IsWhole(level);

        Assert.Equal((spared, 0), (Math.Round(SwingDefence.Spared(rig.State.Self.Qualities, missile: false), 3), SwingDefence.Spared(rig.State.Self.Qualities, missile: true)));
    }

    [RequiresDatsTheory] // SELECT object_Id, value FROM weenie_properties_float WHERE type = 151
    [InlineData(1629, 0)]
    [InlineData(29007, 0.9)]
    [InlineData(16916, 1)]
    public void A_creatures_own_blows_pass_as_much_of_his_shield_as_the_server_says(uint wcid, double passes)
    {
        var rig = new SwingRig(fixture.Dats);
        rig.IsWhole(35);
        const uint Bludgeon = 4;
        var level = SwingDefence.ShieldLevel(rig.State, Bludgeon, Now, bare: false);

        var shielded = new LiveFightLine().FactorFor(rig.State, wcid, Bludgeon, Now, out _);
        rig.State.Policy = Policies.Climber(); // who casts holds no shield
        var bare = new LiveFightLine().FactorFor(rig.State, wcid, Bludgeon, Now, out _);

        Assert.Equal(passes, CreatureArms.RatingsOf(wcid).IgnoresShield);
        Assert.Equal(bare * Shield(level * (1 - passes)), shielded, 9);
    }

    [RequiresDatsFact]
    public void A_weapon_that_passes_a_shield_is_read_with_the_creature_that_holds_it()
    {
        const uint Holder = 10940; // one of its three builds holds such a sword
        var rig = new SwingRig(fixture.Dats);
        rig.IsWhole(35);
        var his = Armed();
        rig.State.Policy = Policies.Climber();
        var bare = Armed();

        Assert.Single(his, o => o.Attack.Weapon?.IgnoresShield == 1);
        Assert.All(his.Zip(bare), o => Assert.True(o.First.Attack.Weapon?.IgnoresShield == 1 ? o.First.Factor == o.Second.Factor : o.First.Factor < o.Second.Factor));

        IReadOnlyList<ArmedOutcome> Armed() => new LiveFightLine { Times = CreatureAttackTimes.For(fixture.Dats) }.ArmedOn(rig.State, Holder, Now)!.Outcomes;
    }

    private static double Shield(double level) => 200 / 3.0 / ((200 / 3.0) + level); // SkillFormula.CalcArmorMod
}

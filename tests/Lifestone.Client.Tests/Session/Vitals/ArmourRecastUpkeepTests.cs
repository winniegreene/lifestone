using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Tests.Session.Vitals;

/// <summary>
/// M6 sprint (<c>m6-armour-recast</c>, <c>docs/session.md</c> section 142): why run 11's held recast was a deadlock, on its own numbers (<c>cache/m6/sprint/run11/step3-levelup.log</c>, the policy line of 2026-11-21 18:24:46.447 UTC:
/// health 212/249, stamina 366/380, mana 157/382, Mana Conversion 261, a kill 22.3 s; the hold of 18:24:49.860: "157 of the 381 the way out needs (cast up to 294 + reserve 87)"). The policy is unchanged; what changed is the
/// ceiling the fight hands it. At master's ceiling of 294 the target is 381, one under her maximum: no press can "reach" it (the policy cuts a press's give at the missing mana and then takes its cost out), and the press toward it
/// waits for its whole give, which does not fit. At the pass's own worst roll (Impenetrability VI on her 9 Clothing pieces, 60 + 12 x 9 = 168) the target is 255 and the press that reaches it goes at once.
/// These pass on master too: they are the mechanism's evidence; the fight's tests (<c>FightArmourRecastTests</c>) are the fix's. Section 152 (<c>m6-press-reach-top</c>) closed the arithmetic at the top: the first test now reads
/// the press that reaches the target one under her maximum (on the code before it, the wait), and is that fix's test.
/// </summary>
public sealed class ArmourRecastUpkeepTests
{
    private static readonly LadderVitalsPolicy Rules = LadderLoader.WarMage.VitalsPolicy;

    /// <summary>Her Stamina to Mana Self II to VI and Meditative Trance (VII), as her book held them; base mana and rows <see cref="BuffStatMods"/>, power the SpellTable's 50 to 300.</summary>
    private static readonly FillLevel[] Presses =
    [
        .. Enumerable.Range(2, 6).Select(level => new FillLevel(level - 2, level, BuffStatMods.StaminaToManaBaseMana[level - 1], (uint)(level == 1 ? 1 : (level - 1) * 50), Rules.SelfSeconds(level), BuffStatMods.StaminaToMana[level - 1])),
    ];

    private const uint Reserve = 87; // the way out's line of the hold: "reserve 87"

    private const uint ManaConversion = 261;

    private static VitalsPolicyFacts Run11(uint ceiling) => new()
    {
        Health = 212,
        HealthMax = 249,
        Stamina = 366,
        StaminaMax = 380,
        Mana = 157,
        ManaMax = 382,
        ManaConversion = ManaConversion,
        HealthRegen = 0.101,
        StaminaRegen = 0.645,
        ManaRegen = 0.43,
        SecondsPerKill = 22.3,
        AttacksPerSecond = 0.58,
        DamagePerSecond = 1.19,
        BurstPerSecond = 4.33,
        BiggestHit = 6,
        BoltLevel = 6,
        BoltBaseMana = 30,
        BoltPower = 250,
        BoltSeconds = Rules.BoltSeconds(6),
        BoltMeanDamage = 130,
        BoltSpread = 70,
        BoltLandChance = 0.95,
        KillHealth = 400,
        TargetHealth = 400, // a fresh target: the bolt-first rule does not decide
        FullestHealth = 0,
        FullestStamina = 0,
        EmergencyLine = 0,
        Presses = Presses,
        Upkeep = new[] { new UpkeepLine("Impenetrability", 0, ceiling, ManaConversionModel.ExpectedCost(ceiling, 250, ManaConversion), 0) },
        UpkeepReserve = Reserve,
        ManaDrinkGive = 0,
        Attackers = 2,
    };

    [Fact]
    public void At_masters_ceiling_the_target_one_under_her_maximum_is_reached_by_a_press_now_that_its_cost_comes_first_m6_press_reach_top()
    {
        // Section 142 left this open (TODO(m6-press-reach-top)): the policy cut a press's give at the missing mana and then took its cost out, so no press "reached" a target within its cost of her maximum, and the recast
        // waited (Bolt, UpkeepPressWaitsWhy, on the code before section 152). ACE takes the cost first and cuts the give at the mana missing after it (Player_Magic.cs 857, WorldObject_Magic.cs 734 @95ef426d).
        var f = Run11(294); // Brogard's Defiance on all 16 equipped items: 70 + 14 x 16
        var plan = VitalsPolicy.Decide(in f, Rules);
        Assert.Equal(381u, plan.Upkeep.Target); // the live "of the 381"
        Assert.Equal(VitalsMove.Press, plan.Choice.Move);
        Assert.True(plan.Choice.Upkeep);
        Assert.Equal("upkeep: the press reaches the target", plan.Choice.Why);
        var press = Presses[plan.Choice.Index];
        Assert.True(f.Mana - ManaConversionModel.ExpectedCost(press.BaseMana, press.Power, ManaConversion) + plan.Choice.Give >= plan.Upkeep.Target, "the press ends at the target or over it, as ACE adds it");
    }

    [Fact]
    public void At_the_pass_casts_worst_roll_the_press_that_reaches_the_guards_number_goes_at_once()
    {
        Assert.Equal(168u, 60u + (12u * 9u)); // Impenetrability VI (base mana 60, mana mod 12: ArmourBanesDatTests) on her 9 Clothing pieces
        var f = Run11(168);
        var plan = VitalsPolicy.Decide(in f, Rules);
        Assert.Equal(255u, plan.Upkeep.Target);
        Assert.Equal(VitalsMove.Press, plan.Choice.Move);
        Assert.True(plan.Choice.Upkeep);
        Assert.Equal("upkeep: the press reaches the target", plan.Choice.Why);
    }
}

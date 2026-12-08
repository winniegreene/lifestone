using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Tests.Session.Vitals;

/// <summary>
/// Her mana dance in a fight is Revitalize Self, then Stamina to Mana Self (<c>docs/autopilot-rules.md</c>, "Staying alive"; <c>docs/session.md</c> section 119). The vitals policy casts the Revitalize itself
/// (<see cref="VitalsMove.Revitalize"/>). These rows are her live numbers in the Tusker Armory (<c>cache/m6/sprint/run-fresh-m6r7/one-window.log</c>, Qwinnie at level 52, 2026-12-08). From 16:39:57 to 16:42:33 UTC her stamina sat at
/// 23 to 82 of 340 while the policy chose the bolt ("no fill is due: the stamina is not ready for a press", 705 times in the run), and she died at 16:43:15.
/// </summary>
public sealed class PolicyRevitalizeTests
{
    private static readonly LadderVitalsPolicy Rules = LadderLoader.WarMage.VitalsPolicy;

    // Her Stamina to Mana Self II, IV, V and VI (the simulator's "her means", fight-sim matchup 11540 --her Qwinnie: no III); base mana BuffStatMods.StaminaToManaBaseMana, power the SpellTable's (VitalsPolicyTests' rows).
    private static readonly FillLevel[] AllPresses =
    [
        new(0, 2, 20, 50, Rules.SelfSeconds(2), BuffStatMods.StaminaToMana[1]),
        new(1, 4, 40, 150, Rules.SelfSeconds(4), BuffStatMods.StaminaToMana[3]),
        new(2, 5, 50, 200, Rules.SelfSeconds(5), BuffStatMods.StaminaToMana[4]),
        new(3, 6, 60, 250, Rules.SelfSeconds(6), BuffStatMods.StaminaToMana[5]),
    ];

    // Her Revitalize Self III to VI (the run cast these four and no other: 21 "mana: revitalize:" lines); base mana BuffStatMods.RevitalizeBaseMana, power the SpellTable's, rows 30 to 60, 40 to 80, 60 to 120 and 80 to 160.
    private static readonly BoostLevel[] Refill =
    [
        new(0, 3, BuffStatMods.RevitalizeBaseMana[2], 100, Rules.SelfSeconds(3), BuffStatMods.BoostOf(1179)!.Value),
        new(1, 4, BuffStatMods.RevitalizeBaseMana[3], 150, Rules.SelfSeconds(4), BuffStatMods.BoostOf(1180)!.Value),
        new(2, 5, BuffStatMods.RevitalizeBaseMana[4], 200, Rules.SelfSeconds(5), BuffStatMods.BoostOf(1181)!.Value),
        new(3, 6, BuffStatMods.RevitalizeBaseMana[5], 250, Rules.SelfSeconds(6), BuffStatMods.BoostOf(1182)!.Value),
    ];

    private const uint ManaConversion = 242;

    /// <summary>
    /// The policy's line at 16:40:04.521Z: health 226/226, Mana Conversion 242, a kill 19.1 s, attacks 0.52 a second, incoming 1.67 a second and 1.7 in the burst, the biggest hit 10, regeneration 0.098, 0.645 and 0.43 a second,
    /// one attacker, no stamina source read; Flame Bolt VI ("mana 162 of up to 30", "mean hit 145", "hit 87%"); the emergency's line 136; no way out armed. The presses offered are those her mana lets land at the try chance, as
    /// the fight offers them (<c>FightScenario.TryPolicyFacts</c>).
    /// </summary>
    private static VitalsPolicyFacts Armory(uint stamina, uint mana, double target = 435, bool refill = true, uint manaMax = 359) => new()
    {
        Health = 226,
        HealthMax = 226,
        Stamina = stamina,
        StaminaMax = 340,
        Mana = mana,
        ManaMax = manaMax,
        ManaConversion = ManaConversion,
        HealthRegen = 0.098,
        StaminaRegen = 0.645,
        ManaRegen = 0.43,
        SecondsPerKill = 19.1,
        AttacksPerSecond = 0.52,
        DamagePerSecond = 1.67,
        BurstPerSecond = 1.7,
        BiggestHit = 10,
        BoltLevel = 6,
        BoltBaseMana = 30,
        BoltPower = 250,
        BoltSeconds = Rules.BoltSeconds(6),
        BoltMeanDamage = 145,
        BoltSpread = 0,
        BoltLandChance = 0.87,
        KillHealth = 435,
        TargetHealth = target,
        EmergencyLine = 136,
        Presses = AllPresses.Where(p => ManaConversionModel.LandingChance(p.BaseMana, p.Power, ManaConversion, mana) >= ManaConversionModel.DefaultTryChance).ToArray(),
        Revitalizes = refill ? Refill : ReadOnlyMemory<BoostLevel>.Empty,
        StaminaFullPercent = 90,
        TryChance = ManaConversionModel.DefaultTryChance,
        Attackers = 1,
    };

    [Fact]
    public void Her_mana_dance_in_a_fight_is_Revitalize_Self_then_the_press()
    {
        var rows = new (string Case, VitalsPolicyFacts Facts, VitalsMove Move, int Level, string Why)[]
        {
            ("16:40:04, stamina 78 of 340, the mana short: the bolt before", Armory(78, 162), VitalsMove.Revitalize, 6, VitalsPolicy.RevitalizeFeedsWhy),
            ("stamina 40 of 340, the mana short", Armory(40, 162), VitalsMove.Revitalize, 6, VitalsPolicy.RevitalizeFeedsWhy),
            ("the mana pays V and not VI with the bolt in hand: V's own whole roll", Armory(40, 95), VitalsMove.Revitalize, 5, VitalsPolicy.RevitalizeFeedsWhy),
            ("under the mana floor, stamina 2: III is payable with the press's try floor in hand", Armory(2, 48), VitalsMove.Revitalize, 3, VitalsPolicy.RevitalizeUnderFloorWhy),
            ("16:42:07, stamina 2 and mana 20: no Revitalize is payable at its base (III's 40), so the mana order decides", Armory(2, 20), VitalsMove.Bolt, -1, VitalsPolicy.ManaOrderDecidesWhy),
            ("16:42:01, stamina 22 and mana 6: the press pays, and goes first", Armory(22, 6), VitalsMove.Press, 2, "under the mana floor"),
            ("under the floor, the next bolt likely kills: the bolt stays ahead", Armory(2, 48, target: 100), VitalsMove.Bolt, -1, VitalsPolicy.ManaOrderDecidesWhy),
            ("over the floor, the next bolt likely kills: the bolt stays ahead", Armory(40, 162, target: 100), VitalsMove.Bolt, -1, "the next bolt likely kills"),
            ("stamina 330 of 340: no roll fits the 10 missing", Armory(330, 162), VitalsMove.Bolt, -1, "no fill is due"),
            ("the mana full, stamina 200: VI's 160 does not fit the 140 missing, and a lower level is not taken", Armory(200, 359), VitalsMove.Bolt, -1, "no fill is due"),
            ("the mana full, stamina 180: VI's whole roll fits, and she keeps her stamina up", Armory(180, 359), VitalsMove.Revitalize, 6, VitalsPolicy.RevitalizeKeepsWhy),
            ("no Revitalize offered (the refill off or set aside): the bolt, as before", Armory(78, 162, refill: false), VitalsMove.Bolt, -1, "no fill is due: the stamina is not ready for a press"),
        };

        foreach (var (name, facts, move, level, why) in rows)
        {
            var plan = VitalsPolicy.Decide(in facts, Rules);
            var c = plan.Choice;
            var at = c.Move == VitalsMove.Revitalize ? facts.Revitalizes.Span[c.Index].Level : c.Move == VitalsMove.Press ? facts.Presses.Span.ToArray().First(p => p.Index == c.Index).Level : -1;
            Assert.True(c.Move == move && at == level && c.Why == why, $"{name}: {plan.Describe(in facts)}");
            if (c.Move == VitalsMove.Revitalize)
            {
                var row = facts.Revitalizes.Span[c.Index].Row;
                Assert.True(row.Max <= facts.StaminaMax - facts.Stamina, $"{name}: the whole roll fits ({row.Max} of {facts.StaminaMax - facts.Stamina} missing)");
                Assert.Equal(row.Boost + (row.Variance / 2.0), c.Give); // the roll's mean, at a cast chance of 1
            }
        }
    }

    [Fact]
    public void Under_the_ready_line_a_Revitalizes_whole_roll_fits_so_no_stamina_is_left_with_neither()
    {
        // The line was 228 live: the top less a stamina drain's give of 112 counted at the kind's stamina. With VI offered it is the top less VI's top roll, 180: at 180 and under VI fits, over it the press is ready.
        var with = Armory(78, 162);
        var lines = VitalsPolicy.Lines(in with, VitalsPolicy.Budget(in with, Rules), Rules);
        Assert.Equal(340u - 160u, lines.StaminaReady);

        var without = Armory(78, 162, refill: false);
        var regen = without.StaminaRegen * without.SecondsPerKill;
        Assert.Equal(340u - (uint)Math.Ceiling(regen), VitalsPolicy.Lines(in without, VitalsPolicy.Budget(in without, Rules), Rules).StaminaReady); // no drain and no refill: within a kill's regeneration of full

        for (var stamina = 0u; stamina < 340; stamina += 5)
        {
            var move = VitalsPolicy.Decide(Armory(stamina, 162), Rules).Choice.Move;
            Assert.True(move is VitalsMove.Revitalize or VitalsMove.Press || stamina >= lines.StaminaReady, $"stamina {stamina}: {move}");
        }
    }
}

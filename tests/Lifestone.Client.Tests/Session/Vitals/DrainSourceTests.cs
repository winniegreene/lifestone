using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Tests.Shared.Net;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Vitals;

/// <summary>
/// The climber's health drain under the vitals policy: no drain offered leaves the pull's health line at its floor and emergency line, and a drain goes only to a creature its level reaches.
/// The live faults: r6 one-window.log 2026-12-07T10:44:44.099Z, a Drain Health Other I refused out of range at 10.1 m set the rule aside, and the next policy line read "pull mana 35 health 98" of 98; the pull then cast Heal Self at
/// 10:44:52.548Z ("health 98 of 98 (100%: within one drain of full"). The same jump at r6 15:37:45.413Z and r5 2026-12-06T14:28:49.639Z. No log line shows which source the refused drain had: the fallback to the target and a level
/// whose range is short of the source are proved here on the code path.
/// </summary>
public sealed class DrainSourceTests(ITestOutputHelper output)
{
    public enum Row
    {
        /// <summary>The drain is set aside (or unpaid): no health drain is offered, so the pull's health line is the floor and the emergency line, not her full health.</summary>
        AsideKeepsThePullLineOffFull,

        /// <summary>The creature is within the drain line's longest reach but past Drain Health Other I's, the level the policy prices best here: level I is not offered at it, and the drain that goes reaches.</summary>
        ALevelThatDoesNotReachIsNotOffered,

        /// <summary>No creature is within any level's reach: no source (not the target), no drain offered.</summary>
        NoCreatureInReachOffersNoDrain,
    }

    [Theory]
    [InlineData(Row.AsideKeepsThePullLineOffFull)]
    [InlineData(Row.ALevelThatDoesNotReachIsNotOffered)]
    [InlineData(Row.NoCreatureInReachOffersNoDrain)]
    public void A_drain_is_offered_only_from_a_source_its_level_reaches_and_none_offered_adds_nothing_to_the_pull_line(Row row)
    {
        if (row == Row.AsideKeepsThePullLineOffFull)
        {
            var rules = LadderLoader.WarMage.VitalsPolicy;
            var f = Facts() with { HealthDrains = ReadOnlyMemory<FillLevel>.Empty };
            var lines = VitalsPolicy.Lines(in f, VitalsPolicy.Budget(in f, rules), rules);
            Assert.Equal(Math.Max(lines.HealthFloor, (uint)Math.Ceiling(f.EmergencyLine)), lines.PullHealth);
            Assert.True(lines.PullHealth < f.HealthMax, $"the pull's health line {lines.PullHealth} of {f.HealthMax}");

            var offered = Facts();
            var withDrain = VitalsPolicy.Lines(in offered, VitalsPolicy.Budget(in offered, rules), rules);
            Assert.True(withDrain.PullHealth > lines.PullHealth, "a drain offered still sets the line within one drain of full");
            return;
        }

        // The rig's tusker stands 20 m off (FightManaTests.PlayerY 20, the tusker at 40). Level I reaches 10 m; the other levels reach 33 m in the second row and 10 m in the third.
        const float TuskerMetres = 20;
        var r = new FightManaTests.Rig(mana: 400, stamina: 200, knowsDrain: true, lifeMagicRanks: 400) { HitsToKill = 400 };
        r.R.H.State.Self.Name = MageTemplate.ClimberName;
        r.R.H.State.Policy = Policies.Climber();
        r.Caster.ManaRegenPerSecond = 20;
        var drainIds = ScriptedCaster.DrainLine.Spells.Select(s => s.Id).ToHashSet();
        var levelI = ScriptedCaster.DrainLine.Spells[0].Id;
        foreach (var id in drainIds)
        {
            r.Caster.Table[id] = r.Caster.Table[id] with { BaseRangeConstant = id != levelI && row == Row.ALevelThatDoesNotReachIsNotOffered ? 33f : 10f, BaseRangeMod = 0f };
        }

        r.AddTusker(FightManaTests.PlayerY + TuskerMetres);
        r.R.H.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out _, out var max);
        r.Caster.SetHealth(max * 63 / 100); // over the emergency line (60 %) and the drain rule's own (50 %)
        var scenario = r.Scenario();
        var lastHit = double.NegativeInfinity;
        r.Run(scenario, 10, 0.1, () =>
        {
            if (r.Now - lastHit >= 1)
            {
                // A hit of two thirds of her health each second (the rig's own health stays where it was set): the policy's health floor is over her health, so a drain is due at once.
                lastHit = r.Now;
                r.R.Server((p, s) => AceM3Writers.DefenderNotification(p, s, "Tusker Slave", 4, 0.1, max * 2 / 3, 4, false, 0));
            }

            return false;
        });

        foreach (var line in r.Log.Lines.Where(l => l.Contains("vitals policy: ", StringComparison.Ordinal) || l.Contains("drain", StringComparison.Ordinal)).Take(30))
        {
            output.WriteLine(line);
        }

        var life = r.R.H.State.Self.Qualities.TryGetSkill(MageTemplate.LifeMagic, out var skill) ? skill.Init + skill.Ranks : 0u;
        var drains = r.Caster.Answered.Where(a => drainIds.Contains(a.Spell)).ToList();
        Assert.All(drains, d => Assert.True(FightScenario.CastRange(r.Caster.Table[d.Spell], life) >= TuskerMetres, $"{r.Caster.Table[d.Spell].Name} reaches {FightScenario.CastRange(r.Caster.Table[d.Spell], life)} m, the source {TuskerMetres} m off"));
        if (row == Row.ALevelThatDoesNotReachIsNotOffered)
        {
            Assert.NotEmpty(drains);
        }
        else
        {
            Assert.Empty(drains);
            Assert.Contains(r.Log.Lines, l => l.Contains("health: no drain source: no creature a drain takes from within the drain's reach 10 m", StringComparison.Ordinal));
        }
    }

    /// <summary>Level 40 in the Tusker Abode, as <c>VitalsPolicyTests</c> reads her (cache/m6/14/live/abode2), with Drain Health Other I to IV offered (spell rows 1237-1240).</summary>
    private static VitalsPolicyFacts Facts()
    {
        var rules = LadderLoader.WarMage.VitalsPolicy;
        return new()
        {
            Health = 120,
            HealthMax = 156,
            Stamina = 221,
            StaminaMax = 221,
            Mana = 332,
            ManaMax = 332,
            ManaConversion = 213,
            HealthRegen = VitalsPolicy.Regen(VitalsPolicy.HealthAtOne, VitalsPolicy.CombatStance, 2.15, 72, 94),
            StaminaRegen = VitalsPolicy.Regen(VitalsPolicy.StaminaAtOne, VitalsPolicy.CombatStance, 2.15),
            ManaRegen = VitalsPolicy.Regen(VitalsPolicy.ManaAtOne, 1, 2.15),
            SecondsPerKill = 34.1 * 60 / 98,
            AttacksPerSecond = 818 / 2046.0,
            DamagePerSecond = 2274 / 2046.0,
            BiggestHit = 10,
            BoltLevel = 5,
            BoltBaseMana = 25,
            BoltPower = 200,
            BoltSeconds = rules.BoltSeconds(5),
            BoltMeanDamage = ((68 + 136) / 2.0) + (68 * (302 - 200) / 1000.0) + (VitalsPolicy.CritChance * 0.5 * 136),
            BoltSpread = 68,
            BoltLandChance = GearCasts.Chance(302, 200) * ManaConversionModel.SkillChance(302u, 171u),
            KillHealth = 250,
            KillStamina = 480,
            TargetHealth = 250,
            FullestHealth = 250,
            FullestStamina = 480,
            EmergencyLine = 70, // under the Abode's 94, so a drain's term (156 less its give) stands above it
            HealthDrains = new FillLevel[]
            {
                new(0, 1, 10, 38, rules.OtherSeconds(1), new TransferRow(1237, 2, 2, 0.25f, -1f, 60)),
                new(1, 2, 20, 88, rules.OtherSeconds(2), new TransferRow(1238, 2, 2, 0.25f, -0.6f, 80)),
                new(2, 3, 30, 138, rules.OtherSeconds(3), new TransferRow(1239, 2, 2, 0.25f, -0.33f, 100)),
                new(3, 4, 40, 188, rules.OtherSeconds(4), new TransferRow(1240, 2, 2, 0.25f, 0f, 100)),
            },
        };
    }
}

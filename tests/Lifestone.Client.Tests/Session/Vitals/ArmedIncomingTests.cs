using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Tests;
using Lifestone.Net.Messages;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Vitals;

/// <summary>
/// The derived incoming of a creature whose weapon ACE rolls from its wielded treasure, as the vitals guard, the walk's line and its coming creatures read it (<see cref="LiveFightLine.DerivedOn"/>). Dora's run at
/// Lethe (cache/dora/lethe-60-lbr/game-logs/lifestone.log, 05:47:31 UTC) priced each Raider Juggernaut (36836) at 3.53 a second from the creature table's body part, hit 273, through her armour 0.079 and resistance
/// 0.35; its hits on her were 51 and 131. ACE builds it with a Lugian Axe, a Lugian Morning Star, a Rock or nothing (treasure_wielded 424, creature-arms.json), and each of the three states IgnoreMagicArmor and
/// IgnoreMagicResist: its hit meets her pieces bare, no body armour and none of her protections (Monster_Melee.cs:427-439, 501-516 @95ef426d).
/// </summary>
public sealed class ArmedIncomingTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private const uint Juggernaut = 36836;

    private const uint ResistFloat = 0x2000000 | EnchantmentRules.Multiplicative | 0x1000 | FightLines.FloatKind;
    private const uint BodyArmour = 0x2000000 | EnchantmentRules.Additive | 0x2000 | FightLines.BodyArmourKind;

    private static EnchantmentDesc Ench(ushort spell, ushort category, uint power, uint type, uint key, float value) =>
        new(spell, 1, category, 0, power, 0, 3600, 0x50000001, 0f, 0f, 0.0, type, key, value, 0, (type & EnchantmentRules.Additive) != 0 ? EnchantmentBucket.Additive : EnchantmentBucket.Multiplicative);

    /// <summary>Her with Armor Self VII (body armour 225) and Bludgeoning Protection VII (x0.35), no piece read and no defence skill read: every strike lands.</summary>
    private static GameState Her()
    {
        var state = new GameState();
        state.Self.Qualities.IsKnown = true;
        state.Self.Qualities.Vitals[MageTemplate.MaxHealth] = new VitalDesc(MageTemplate.MaxHealth, 284, 0, 0, 284);
        state.Self.Qualities.Enchantments = [Ench(2101, 901, 300, BodyArmour, 0, 225f), Ench(2152, 900, 300, ResistFloat, FightLines.ResistBludgeonKey, 0.35f)];
        return state;
    }

    [RequiresDatsFact]
    public void A_wielded_treasure_creature_is_read_over_the_outcomes_of_its_arms_and_its_hollow_weapons_pass_her_magic()
    {
        var times = CreatureAttackTimes.For(fixture.Dats);
        var line = new LiveFightLine { Times = times };
        var state = Her();
        var kind = Bestiary.Find(Juggernaut)!;
        var fact = CreatureFacts.All.Find(Juggernaut)!;

        var armed = line.ArmedOn(state, Juggernaut, 0);
        Assert.NotNull(armed);
        output.WriteLine(armed.Words());
        Assert.Equal(4, armed.Outcomes.Count);
        Assert.Equal(1.0, armed.Outcomes.Sum(o => o.Attack.Chance), 5);

        // a weapon's outcome meets no body armour and no protection; the bare-handed one meets both
        var (bare, buffed) = (ArmorReport.ArmourFactor([], 0, 0, 0), ArmorReport.ArmourFactor([], 225, 0, 0) * 0.35);
        Assert.All(armed.Outcomes.Where(o => o.Attack.Armed), o => Assert.Equal(bare, o.Factor, 9));
        Assert.Equal(buffed, armed.Outcomes.Single(o => !o.Attack.Armed).Factor, 6); // the protection is a float on the wire
        Assert.All(armed.Outcomes, o => Assert.Null(o.Timing.Todo)); // each outcome is timed with what it holds: no approximate timing

        // the mean over the outcomes, each the timing's own rate at the outcome's mean hit
        var her = DefenceRead.Of(state.Self.Qualities);
        var expected = armed.Outcomes.Sum(o => o.Attack.Chance * o.Timing.PerSecondOn(FightLines.MeanHit(o.Attack.Attack!.Hitter), o.Factor, null, her));
        Assert.Equal(expected, armed.PerSecond, 9);
        Assert.Equal(armed.Outcomes.Where(o => o.Attack.Chance > 0).Max(o => FightLines.CriticalHit(o.Attack.Attack!.Hitter) * o.Factor), armed.LargestHit, 9);

        // the guard's and the walk's read is this one; the kind's one timing at the body part, the 3.5 a second of the live run, was the bare-handed spawn's alone
        var derived = line.DerivedOn(state, Juggernaut, kind.Identity.Name, fact, 0);
        Assert.Same(armed.Outcomes[0].Timing, derived.Armed!.Outcomes[0].Timing);
        Assert.Equal(armed.PerSecond, derived.PerSecond, 9);
        var one = times.Of(Juggernaut, kind.Identity.Name);
        Assert.Contains(AttackTimings.ApproximateTodo, one.Todo, StringComparison.Ordinal);
        var old = one.PerSecondOn(FightLines.MeanHit(fact.Hitter), line.FactorFor(state, Juggernaut, fact.DamageTypes, 0, out _), null, her);
        output.WriteLine($"over its arms {armed.PerSecond:0.##}/s; its one timing at the body part {old:0.##}/s");
        Assert.Equal(old, armed.Outcomes.Single(o => !o.Attack.Armed).PerSecond, 9);
        Assert.True(armed.PerSecond > 5 * old, $"over its arms {armed.PerSecond:0.##}/s against the body part's {old:0.##}/s");

        // the walk's line prices it by the same read and says so
        var attackers = line.ReadAttackers(state, [new PresentAttacker(0x80013726, Juggernaut, kind.Identity.Name, 2)], 0, 0, 0);
        Assert.Equal(armed.PerSecond, attackers.ModelPerSecond, 9);
        Assert.Equal(armed.LargestHit, attackers.Critical, 9);
        Assert.Contains("over its arms (creature-arms.json)", attackers.Why(), StringComparison.Ordinal);
    }

    [RequiresDatsFact]
    public void A_kind_that_never_holds_anything_keeps_its_one_timing()
    {
        var times = CreatureAttackTimes.For(fixture.Dats);
        var line = new LiveFightLine { Times = times };
        var state = Her();
        const uint golem = 23082; // Nubilous Golem: no row in creature-arms.json
        Assert.Empty(CreatureArms.OutcomesOf(golem));
        Assert.Null(line.ArmedOn(state, golem, 0));

        var fact = CreatureFacts.All.Find(golem)!;
        var derived = line.DerivedOn(state, golem, "Nubilous Golem", fact, 0);
        var factor = line.FactorFor(state, Juggernaut, fact.DamageTypes, 0, out _);
        Assert.Null(derived.Armed);
        Assert.Equal(times.Of(golem, "Nubilous Golem").PerSecondOn(FightLines.MeanHit(fact.Hitter), factor, line.SpellResistance, DefenceRead.Of(state.Self.Qualities)), derived.PerSecond, 9);
        Assert.Equal(Math.Max(FightLines.CriticalHit(fact.Hitter) * factor, times.Of(golem, "Nubilous Golem").LargestSpellHit(line.SpellResistance, line.SpellVulnerability)), derived.LargestHit, 9); // its Lightning Bolt IV under its own Lightning Vulnerability IV
    }
}

using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Tests;
using Lifestone.Net.Messages;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Vitals;

/// <summary>
/// A creature whose own weenie states IgnoreMagicArmor and IgnoreMagicResist, with no weapon in its hands: ACE reads both off the attacker for every hit (Monster_Melee.GetArmorMod, Monster_Melee.cs:426-439 and 501-516;
/// Creature.GetResistanceMod, Creature_Properties.cs:100-107 @95ef426d), so its body parts' hits meet her pieces bare, no Armor Self and none of her protections. The derived read
/// (<see cref="LiveFightLine.DerivedOn"/>, <see cref="LiveFightLine.ReadAttackers"/>, <see cref="LiveFightLine.FactorFor"/>) applies them through <see cref="LiveFightLine.PassesOf"/>.
/// </summary>
public sealed class HollowAttackerTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private const uint AugmentedOlthoi = 14874;

    private const uint ResistFloat = 0x2000000 | EnchantmentRules.Multiplicative | 0x1000 | FightLines.FloatKind;
    private const uint BodyArmour = 0x2000000 | EnchantmentRules.Additive | 0x2000 | FightLines.BodyArmourKind;

    private static EnchantmentDesc Ench(ushort spell, ushort category, uint power, uint type, uint key, float value) =>
        new(spell, 1, category, 0, power, 0, 3600, 0x50000001, 0f, 0f, 0.0, type, key, value, 0, (type & EnchantmentRules.Additive) != 0 ? EnchantmentBucket.Additive : EnchantmentBucket.Multiplicative);

    /// <summary>
    /// Her with Armor Self VII (body armour 225) and a protection of x0.35 on each of the seven types, no piece read and no defence skill read: every strike lands, and a hit that meets her magic is cut to
    /// 66.67 / (66.67 + 225) x 0.35 (SkillFormula.CalcArmorMod).
    /// </summary>
    private static GameState Her()
    {
        var state = new GameState();
        state.Self.Qualities.IsKnown = true;
        state.Self.Qualities.Vitals[MageTemplate.MaxHealth] = new VitalDesc(MageTemplate.MaxHealth, 284, 0, 0, 284);
        var protections = new[] { 0x1u, 0x2u, 0x4u, 0x8u, 0x10u, 0x20u, 0x40u }.Select((bit, i) => Ench((ushort)(2150 + i), (ushort)(900 + i), 300, ResistFloat, FightLines.ResistanceKey(bit), 0.35f));
        state.Self.Qualities.Enchantments = [Ench(2101, 950, 300, BodyArmour, 0, 225f), .. protections];
        return state;
    }

    /// <summary>
    /// Dora's death in the Olthoi Brood Hive (b35-hive-584b-hunt/game-console.txt, 08:38:30.486Z): the as-they-come read derived 1.38 a second and a largest hit of 4.1 at a factor of 0.0271, her magic counted;
    /// its hits were 64, 41, 55 and 66 electrical (08:38:36.366 to 08:38:39.899). The facts, read with SELECTs through server/runtime/mariadb-ace.cnf: weenie_properties_body_part of 14874, keys 18, 19 and 20 pierce
    /// d_Val 20 (d_Var 0.5, 0 and 0.75) and key 22 Breath electric (64) d_Val 20, d_Var 0.5; weenie_properties_attribute 1 Strength 310; weenie_properties_bool 65 IgnoreMagicResist and 66 IgnoreMagicArmor both 1;
    /// no wielded weapon (weenie_properties_create_list destination 9 only, the keys of its loot). ACE's hit: 20 x GetAttributeMod(310) = 20 x (1 + 255 x 0.011) = 76.1, a critical x2 = 152.2 (SkillFormula.GetAttributeMod,
    /// DamageEvent.DoCalculateDamage); the breath's range 38.1 to 76.1 holds every live hit, which no factor of 0.0271 could give.
    /// </summary>
    [RequiresDatsFact]
    public void The_augmented_olthoi_hits_her_past_her_armour_magic_and_her_protections()
    {
        var line = new LiveFightLine { Times = CreatureAttackTimes.For(fixture.Dats) };
        var state = Her();
        var fact = CreatureFacts.All.Find(AugmentedOlthoi)!;
        Assert.Equal(20, fact.Hitter.DVal);
        Assert.Equal(310, fact.Hitter.Strength);
        Assert.Equal(0x42u, fact.DamageTypes); // pierce parts and the electric breath
        Assert.Equal(20 * (1 + (255 * 0.011)), FightLines.MaxHit(fact.Hitter), 3);
        Assert.Null(line.ArmedOn(state, AugmentedOlthoi, 0));
        Assert.Equal((true, true), LiveFightLine.PassesOf(AugmentedOlthoi));

        var bare = ArmorReport.ArmourFactor([], 0, 0, 0);
        var magic = ArmorReport.ArmourFactor([], 225, 0, 0) * 0.35;
        var derived = line.DerivedOn(state, AugmentedOlthoi, "Augmented Olthoi", fact, 0);
        output.WriteLine($"{derived.Words()}: {derived.PerSecond:0.##}/s, largest hit {derived.LargestHit:0.#} (her magic counted: factor {magic:0.####}, largest {FightLines.CriticalHit(fact.Hitter) * magic:0.#})");
        Assert.Equal(bare, derived.Factor, 6);
        Assert.Equal(FightLines.CriticalHit(fact.Hitter) * bare, derived.LargestHit, 6);
        var timing = line.Times.Of(AugmentedOlthoi, "Augmented Olthoi");
        Assert.Equal(timing.PerSecondOn(FightLines.MeanHit(fact.Hitter), bare, line.SpellResistance, DefenceRead.Of(state.Self.Qualities), line.SpellVulnerability), derived.PerSecond, 9);
        foreach (var hit in new[] { 64.0, 41.0, 55.0, 66.0 })
        {
            Assert.InRange(hit, FightLines.MaxHit(fact.Hitter) * 0.5 * bare, FightLines.MaxHit(fact.Hitter) * bare); // the breath: d_Val 20, d_Var 0.5
        }

        // every reader of the shared line prices it the same: the guard's race and the walk's line, the approach check and the crossing
        var attackers = line.ReadAttackers(state, [new PresentAttacker(0x80008FE9, AugmentedOlthoi, "Augmented Olthoi", 2)], 0, 0, 0);
        Assert.Equal(derived.PerSecond, attackers.ModelPerSecond, 9);
        Assert.Equal(derived.LargestHit, attackers.Critical, 9);
        Assert.Equal(bare, line.FactorFor(state, AugmentedOlthoi, fact.DamageTypes, 0, out _), 6);
        Assert.Equal(magic, line.FactorFor(state, 0, fact.DamageTypes, 0, out _), 6);
    }

    /// <summary>
    /// The same read over every kind the bestiary holds whose own weenie passes her magic, with a physical hit and nothing in its hands: each is priced bare, where the read before counted her armour's magic, her
    /// Armor Self and her protections. A kind that holds arms is read over them (<see cref="LiveFightLine.ArmedOn"/>), which read the kind's flags before.
    /// </summary>
    [RequiresDatsFact]
    public void Every_unarmed_kind_whose_weenie_passes_her_magic_is_priced_past_it()
    {
        var line = new LiveFightLine { Times = CreatureAttackTimes.For(fixture.Dats) };
        var state = Her();
        var misread = new List<(uint Wcid, string Name, double Before, double After, double Critical, bool Armour, bool Life)>();
        foreach (var kind in Bestiary.All.OrderBy(k => k.Identity.Wcid))
        {
            var wcid = kind.Identity.Wcid;
            var passes = LiveFightLine.PassesOf(wcid);
            if (!(passes.Armour || passes.Life) || CreatureFacts.All.Find(wcid) is not { } fact || FightLines.MaxHit(fact.Hitter) <= 0 || line.ArmedOn(state, wcid, 0) is not null)
            {
                continue;
            }

            var derived = line.DerivedOn(state, wcid, kind.Identity.Name, fact, 0);
            var before = line.FactorFor(state, 0, fact.DamageTypes, 0, out _);
            var expected = (passes.Armour, passes.Life) switch
            {
                (_, true) => ArmorReport.ArmourFactor([], 0, 0, 0), // no Armor Self and no protection; no piece carries magic here
                _ => ArmorReport.ArmourFactor([], 225, 0, 0) * 0.35,
            };
            Assert.Equal(expected, derived.Factor, 6);
            misread.Add((wcid, kind.Identity.Name, before, derived.Factor, FightLines.CriticalHit(fact.Hitter), passes.Armour, passes.Life));
        }

        output.WriteLine($"{misread.Count} unarmed kinds pass her magic: {misread.Count(m => m.Life)} her Armor Self and protections, {misread.Count(m => m.Armour)} her armour's magic");
        foreach (var m in misread)
        {
            output.WriteLine($"{m.Wcid} {m.Name}: factor {m.Before:0.####} -> {m.After:0.####}, critical {m.Critical * m.Before:0.#} -> {m.Critical * m.After:0.#} (IgnoreMagicArmor {m.Armour}, IgnoreMagicResist {m.Life})");
        }

        Assert.Contains(misread, m => m.Wcid == AugmentedOlthoi);
        Assert.All(misread.Where(m => m.Life), m => Assert.True(m.After > m.Before, $"{m.Wcid} {m.Name}"));
    }
}

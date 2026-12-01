using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Tests;
using Xunit;

namespace Lifestone.Client.Tests.Session.Rating;

/// <summary>
/// What the rating reads of a creature beyond its own row (docs/rating.md, "Its damage on her"): the arms it holds, each outcome at its chance; her armour under a hit that passes her magic; a hit of no
/// damage type; the debuffs it lays on her and its life spells. The numbers are worked out here from the same tables by ACE's formulas, each cited where the rating applies it.
/// </summary>
public sealed class IncomingArmsTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint TiatusRaider = 8137, PutridMoar = 87318, RavenHunter = 31404, SlithisSpthis = 27137, Siabot = 38144;
    private const uint ImperilOtherVi = 1327, HarmOtherIv = 1174, DrainHealthOtherVi = 1242;

    /// <summary>The synthetic sheet with her armour as levels: 300 as she stands, 100 with no armour magic, 250 with no body armour, 50 with neither; a body armour of 100.</summary>
    private static HerSheet Levelled()
    {
        var cells = RatingElements.Count * ArmorReport.HitShares.Count;
        return RatingFixtures.Synthetic() with
        {
            Armour = [.. Enumerable.Repeat(ArmorReport.FactorOf(300), cells)],
            ArmourLevels = [.. Enumerable.Repeat(300.0, cells), .. Enumerable.Repeat(100.0, cells), .. Enumerable.Repeat(250.0, cells), .. Enumerable.Repeat(50.0, cells)],
            BodyArmour = 100,
        };
    }

    private static double MeanStrike(LadderHitter hitter, double factor)
    {
        var (low, high, crit) = (FightLines.MaxHit(hitter) * (1 - hitter.DVar) * factor, FightLines.MaxHit(hitter) * factor, hitter.CriticalChance);
        return ((1 - crit) * Incoming.RoundedMean(low, high)) + (crit * Math.Round(FightLines.CriticalHit(hitter) * factor));
    }

    /// <summary>
    /// The Tiatus Raider holds a rock or one of two Lugian weapons (creature-arms.json), and each states IgnoreMagicResist and IgnoreMagicArmor: its hits meet her pieces with no enchantment and no body
    /// armour (the fourth table), and none of her resistance. ACE plays 11.38 a second on Qwinnie's level 82 sheet where the rating read 0.79 (fight-sim matchup 8137 --explain, 2026-11-30).
    /// </summary>
    [RequiresDatsFact]
    public void A_kind_is_rated_over_the_outcomes_of_its_arms_and_a_hollow_weapon_meets_her_bare_armour()
    {
        var kind = Bestiary.Find(TiatusRaider)!;
        var times = CreatureAttackTimes.For(fixture.Dats);
        var her = Levelled();
        var armed = times.ArmedOf(kind);

        Assert.Equal(3, armed.Length);
        Assert.Equal(1.0, armed.Sum(a => a.Attack.Chance), 5);
        Assert.All(armed, a => Assert.True(a.Attack.Armed && a.Attack.Weapon is { IgnoresMagicResist: true, IgnoresMagicArmour: true }));
        Assert.Contains(armed, a => a.Timing.Ranged);

        var incoming = Incoming.Of(her, kind, times, CreaturePaces.None);
        var bare = ArmorReport.FactorOf(50); // no resistance of hers answers: the factor is the armour's alone
        var (attempts, perSecond) = (0.0, 0.0);
        foreach (var (attack, timing) in armed)
        {
            attempts += attack.Chance * timing.HitsPerSecond;
            perSecond += attack.Chance * timing.HitsPerSecond * timing.StrikesLand(timing.Ranged ? her.Defence.Missile : her.Defence.Melee) * MeanStrike(attack.Attack!.Hitter, bare);
        }

        Assert.Equal(attempts, incoming.AttacksPerSecond, 9);
        Assert.Equal(perSecond, incoming.Melee.PerSecond, 6);
        Assert.Null(incoming.Todo);

        // a sheet with no levels read: such a kind meets no armour at all, and the rating says so
        var unread = Incoming.Of(RatingFixtures.Synthetic(), kind, times, CreaturePaces.None);
        Assert.True(unread.PerSecond > incoming.PerSecond);
        Assert.Contains("TODO(rating-ignore-magic-armour)", unread.Todo, StringComparison.Ordinal);
    }

    /// <summary>
    /// The Putrid Moar's part 0 states no damage type (SELECT d_Type, d_Val, d_Var FROM weenie_properties_body_part WHERE object_Id = 87318: 0, 100, 0.75 for key 0). ACE resolves its hit as
    /// DamageType.Undef: her pieces answer nothing and her body armour alone stands. The rating reads that part, for it leaves more of its hit than the hardest typed part behind her pieces.
    /// </summary>
    [Fact]
    public void A_body_part_of_no_damage_type_meets_her_body_armour_alone()
    {
        var kind = Bestiary.Find(PutridMoar)!;
        Assert.Equal((100, 0.75), CreatureArms.UntypedPartOf(PutridMoar));
        var timing = new AttackTiming(PutridMoar, kind.Identity.Name, 2.0, 1.0, 1, [], "pinned");
        var her = Levelled();

        var incoming = Incoming.Of(her, kind, timing, CreaturePaces.None);

        var part = kind.Offence.Hitter with { DVal = 100, DVar = 0.75 };
        Assert.Equal(MeanStrike(part, ArmorReport.FactorOf(100)), incoming.Melee.MeanHit, 6);
        Assert.True(incoming.Melee.MeanHit > MeanStrike(kind.Offence.Hitter, ArmorReport.FactorOf(300) * 0.5));
    }

    /// <summary>
    /// A debuff stands on her for the share of the fight it has landed by. Imperil Other VI takes 200 from her body armour (SELECT stat_Mod_Val FROM spell WHERE id = 1327): her 300 becomes 100. With no
    /// fight given it stands from the first second at the chance one cast lands; over a fight of T seconds, for the mean of 1 - exp(-r t), r its casts that land a second.
    /// </summary>
    [Fact]
    public void An_imperil_stands_on_her_for_the_share_of_the_fight_it_has_landed_by()
    {
        var kind = Bestiary.Find(RatingFixtures.Golem)!; // a kind with no rating of its own; the spell is the Raven Hunter's, pinned on it
        Assert.Contains(Bestiary.Find(RavenHunter)!.Offence.Spells, s => s.Id == ImperilOtherVi);
        Assert.True(CreatureArms.SpellFactOf(ImperilOtherVi) is { IsImperil: true, StatModValue: -200 });
        var imperil = new SpellAttack(ImperilOtherVi, "Imperil Other VI", 0.25, 0, 0, 0, null) { CasterSkill = 240 };
        var timing = new AttackTiming(RatingFixtures.Golem, kind.Identity.Name, 4.0, 0.75, 1, [imperil], "pinned");
        var her = Levelled();
        var lands = imperil.LandsOn(her.Defence.Magic);
        double Mean(double standing) => MeanStrike(kind.Offence.Hitter, ((1 - standing) * ArmorReport.FactorOf(300) * 0.5) + (standing * ArmorReport.FactorOf(100) * 0.5));

        var strict = Incoming.Of(her, kind, timing, CreaturePaces.None);
        Assert.True(strict.Lays);
        Assert.InRange(strict.Melee.MeanHit / Mean(lands), 0.98, 1.02); // the rounding of a hit is taken on each side of the mix

        const double Seconds = 30;
        var arrivals = 0.25 / 4.0 * lands * Seconds;
        var standing = 1 - ((1 - Math.Exp(-arrivals)) / arrivals);
        var fought = Incoming.Of(her, kind, timing, CreaturePaces.None, new FightExposure(Seconds, 1));
        Assert.InRange(fought.Melee.MeanHit / Mean(standing), 0.98, 1.02);
        Assert.True(fought.Melee.MeanHit < strict.Melee.MeanHit);

        // six of them casting land it six times as soon
        var six = Incoming.Of(her, kind, timing, CreaturePaces.None, new FightExposure(Seconds, 6));
        Assert.True(six.Melee.MeanHit > fought.Melee.MeanHit);
    }

    /// <summary>
    /// A creature's life spells on her health. Harm Other IV takes 16 to 33 (SELECT boost, boost_Variance FROM spell WHERE id = 1174: -16, -17). Drain Health Other VI takes 0.4 of her health to 150
    /// (proportion, transfer_Cap of id 1242): 80 of the synthetic sheet's 200.
    /// </summary>
    [Fact]
    public void A_harm_and_a_health_drain_are_priced()
    {
        var her = Levelled();
        var spthis = Bestiary.Find(SlithisSpthis)!;
        var harm = new SpellAttack(HarmOtherIv, "Harm Other IV", 0.5, 0, 0, 0, "unpriced") { CasterSkill = 240 };
        var harmed = Incoming.Of(her, spthis, new AttackTiming(SlithisSpthis, spthis.Identity.Name, 4.0, 0.5, 1, [harm], "pinned"), CreaturePaces.None);
        Assert.Equal(0.5 / 4.0 * harm.LandsOn(her.Defence.Magic), harmed.Spells.HitsPerSecond, 9);
        Assert.Equal(24.5, harmed.Spells.MeanHit, 9);
        Assert.Equal(33, harmed.Spells.LargestHit, 9);

        var siabot = Bestiary.Find(Siabot)!;
        var drain = new SpellAttack(DrainHealthOtherVi, "Drain Health Other VI", 0.5, 0, 0, 0, "unpriced") { CasterSkill = 240 };
        var drained = Incoming.Of(her, siabot, new AttackTiming(Siabot, siabot.Identity.Name, 4.0, 0.5, 1, [drain], "pinned"), CreaturePaces.None);
        Assert.Equal(80, drained.Spells.MeanHit, 9);
        Assert.Equal(150, Incoming.Of(her with { HealthMax = 1000 }, siabot, new AttackTiming(Siabot, siabot.Identity.Name, 4.0, 0.5, 1, [drain], "pinned"), CreaturePaces.None).Spells.MeanHit, 9);
    }
}

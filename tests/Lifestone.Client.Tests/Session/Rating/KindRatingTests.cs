using System.Diagnostics;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Tests;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Rating;

/// <summary>Her bolts on a creature kind (docs/rating.md, "Her bolt on it"): each formula against ACE's own steps, the client's two older means beside it, and the simulator's numbers for one real kind.</summary>
public sealed class KindRatingTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    /// <summary>
    /// ACE's <c>SpellProjectile.CalculateDamage</c> (SpellProjectile.cs:378-560 @95ef426d) played step by step over every outcome: each whole roll from MinDamage to MaxDamage (<c>ThreadSafeRandom.Next(int, int)</c>, both ends in),
    /// plus the skill bonus, plus half of MaxDamage on a critical, times the factor. The closed form's mean and variance are that enumeration's.
    /// </summary>
    [Theory]
    [InlineData(84, 168, 250u, 390u, 0.05, 1.0)] // a level VI bolt's row over its power
    [InlineData(84, 168, 250u, 200u, 0.05, 1.0)] // under its power: no skill bonus
    [InlineData(115, 189, 300u, 390u, 0.05, 0.85)] // a level VII through a resistance
    [InlineData(16, 31, 1u, 50u, 0.0, 2.36)] // no critical; a vulnerability and an elemental caster in the factor
    [InlineData(60, 60, 100u, 100u, 0.25, 1.05)] // no spread at all
    public void The_hit_s_mean_and_variance_are_those_of_ACE_s_roll_played_out(int min, int max, uint power, uint war, double crit, double factor)
    {
        var bolt = new BoltLine(0, 1, 1, "bolt", min, max, power, 1, 1, 1);
        var (mean, variance) = KindRating.Hit(in bolt, war, crit, factor);
        var (sum, squares, weight) = (0.0, 0.0, 0.0);
        var bonus = war > power ? min * ((war - power) / 1000.0) : 0;
        for (var roll = min; roll <= max; roll++)
        {
            foreach (var (critical, p) in new[] { (false, 1 - crit), (true, crit) })
            {
                var damage = (roll + bonus + (critical ? max * 0.5 : 0)) * factor;
                (sum, squares, weight) = (sum + (p * damage), squares + (p * damage * damage), weight + p);
            }
        }

        var expected = sum / weight;
        Assert.Equal(expected, mean, 9);
        Assert.Equal((squares / weight) - (expected * expected), variance, 6);

        // the chance one hit is under a health, against the same enumeration
        foreach (var health in new[] { min * factor * 0.5, expected, (max + bonus) * factor, (max * 1.5 + bonus) * factor + 1 })
        {
            var under = 0.0;
            for (var roll = min; roll <= max; roll++)
            {
                under += ((1 - crit) * ((roll + bonus) * factor < health ? 1 : 0)) + (crit * ((roll + bonus + (max * 0.5)) * factor < health ? 1 : 0));
            }

            Assert.Equal(under / (max - min + 1), KindRating.OneHitUnder(in bolt, war, crit, factor, health), 9);
        }
    }

    /// <summary>
    /// The fight's two means are the rating's one: <see cref="BoltElement.MeanHit"/> and <see cref="WarSpellPicker.MeanHit"/> both give <see cref="KindRating.Hit"/>'s mean, the critical in it, and the picker's rating is the
    /// one it is given (the mastery bonus only with a caster she has mastered, SpellProjectile.cs:735).
    /// </summary>
    [Fact]
    public void The_fight_s_two_means_are_the_rating_s_one()
    {
        Assert.True(WarSpellData.TryGet(80, out var row)); // Lightning Bolt VI
        const uint War = 390, Power = 250;
        var bolt = new BoltLine(RatingElements.IndexOf("electric"), row.Level, row.Id, "Lightning Bolt VI", row.BaseIntensity, row.BaseIntensity + row.Variance, Power, 1, 1, 1);
        var (ace, _) = KindRating.Hit(in bolt, War, VitalsPolicy.CritChance, 1.0);
        var (plain, _) = KindRating.Hit(in bolt, War, 0, 1.0);
        Assert.Equal(ace, BoltElement.MeanHit(row, War, Power), 12);
        Assert.Equal(VitalsPolicy.CritChance * 0.5 * bolt.MaxDamage, ace - plain, 9);

        var picker = new WarSpellPicker(new WarPickSettings());
        var option = new WarOption("bolt", "Lightning Bolt VI", row, Power, 1, false, 60, 1);
        Assert.Equal(ace, picker.MeanHit(option, War, 1.0), 12); // no caster in her hands, or one tough to master
        Assert.Equal(ace * GearScore.MasteryBonus, picker.MeanHit(option, War, GearScore.MasteryBonus), 12);
        Assert.Equal(VitalsPolicy.CritChance, new WarPickSettings().CritChance);
        output.WriteLine($"Lightning Bolt VI at War Magic {War}: the one mean with the critical {ace:0.##} (the plain hit {plain:0.##}); x{GearScore.MasteryBonus} with a caster she has mastered: {picker.MeanHit(option, War, GearScore.MasteryBonus):0.##}");
    }

    /// <summary>The hits a kill takes: exact for one hit, the simulator's for two, and the fight's renewal form (<see cref="VitalsPolicy.BoltsToKill"/>) where the hits are many.</summary>
    [Fact]
    public void The_hits_to_kill_sum_is_exact_for_few_hits_and_meets_the_fight_s_form_for_many()
    {
        var bolt = new BoltLine(0, 1, 1, "bolt", 100, 200, 0, 1, 1, 1);
        var (mean, variance) = KindRating.Hit(in bolt, 0, 0, 1.0);
        double Hits(double health) => KindRating.HitsToKill(health, mean, variance, KindRating.OneHitUnder(in bolt, 0, 0, 1.0, health));
        Assert.Equal(0, Hits(0));
        Assert.Equal(1, Hits(100), 5); // every roll takes it
        Assert.Equal(1 + (50.0 / 101), Hits(150), 3); // the rolls 100 to 149 leave it alive, and a second hit always takes it
        Assert.InRange(Hits(200), 1.99, 2.01);
        Assert.Equal(double.PositiveInfinity, KindRating.HitsToKill(100, 0, 0, 1));

        // the fight's form overstates a kill of one or two bolts (it adds half a bolt's overshoot to a kill that one bolt always makes) and is the sum's limit for many
        VitalsPolicyFacts facts = new() { BoltMeanDamage = mean, BoltSpread = 2 * Math.Sqrt(3 * variance), BoltLandChance = 1 };
        Assert.True(VitalsPolicy.BoltsToKill(facts, 100) > Hits(100) * 1.15);
        foreach (var hits in new[] { 20.0, 40.0, KindRating.RenewalFromHits - 1, KindRating.RenewalFromHits + 1, 300 })
        {
            Assert.InRange(Hits(hits * mean) / VitalsPolicy.BoltsToKill(facts, hits * mean), 0.99, 1.01);
        }
    }

    /// <summary>A synthetic sheet on a real kind: the resistance, the vulnerability against the cleaving, the opener's cost, the regeneration and the best line.</summary>
    [Fact]
    public void A_line_reads_the_kind_s_resistance_the_vulnerability_and_the_opener_s_cost()
    {
        var her = RatingFixtures.Synthetic();
        var golem = Bestiary.Find(RatingFixtures.Golem)!;
        Span<BoltRating> lines = new BoltRating[KindRating.MostLines];
        var count = KindRating.AllLines(her, golem, lines);
        Assert.Equal(3, count); // fire, fire under her vulnerability, cold
        var (fire, fireOpened, cold) = (lines[0], lines[1], lines[2]);

        // the pinned world database's resistances of the Nubilous Golem (creature-resists.json): fire 0, cold 0.85
        Assert.Equal(0, Bestiary.ResistOf(RatingFixtures.Golem, "fire"));
        Assert.Equal((0.0, 0.0, false), (fire.Resist, fire.MeanHit, fire.Kills));
        Assert.False(fireOpened.Kills); // twice nothing
        Assert.Equal(0.85, cold.Resist, 9);
        Assert.Equal(ResistRoll.LandChance(her.WarMagic, (uint)golem.Defence.MagicDefence!.Value), cold.LandChance, 12);
        Assert.Equal((golem.Reward.Xp ?? 0) / cold.SecondsPerKill, cold.XpPerSecond, 6);
        Assert.Equal(cold.CastsToKill * 3.0, cold.SecondsPerKill, 9);
        Assert.Equal(cold.CastsToKill * 20, cold.ManaPerKill, 9);

        var rating = KindRating.Of(her, golem);
        Assert.True(rating.Rated);
        Assert.Equal(cold, rating.Best);

        // a caster that cleaves: the vulnerability is the stronger of the two, never their product (Creature_Properties.cs:132-135)
        var slave = Bestiary.All.Where(k => k.Identity.Name == "Tusker Slave").OrderBy(k => k.Wcid).First(); // several weenies bear the name: the lowest
        uint? slaveWcid = slave.Wcid;
        var cleaving = her with { Cleave = RatingFixtures.Uniform(1.5) };
        var opened = KindRating.Line(cleaving, slave, slave.Vitals.MaxHealth!.Value, slave.Defence.MagicDefence!.Value, her.Bolts[0], her.Vulnerabilities[0]);
        var cleaved = KindRating.Line(cleaving, slave, slave.Vitals.MaxHealth!.Value, slave.Defence.MagicDefence!.Value, her.Bolts[0], null);
        var natural = Bestiary.ResistOf(slaveWcid.Value, "fire");
        Assert.True(natural > 0);
        Assert.Equal((natural * 2.0, natural * 1.5), (opened.Resist, cleaved.Resist));

        // the opener is one more cast of her vulnerability's seconds and mana, over the chance it lands
        var lands = ResistRoll.LandChance(her.LifeMagic, (uint)slave.Defence.MagicDefence!.Value);
        Assert.Equal((opened.CastsToKill * 3.0) + (3.0 / lands), opened.SecondsPerKill, 9);
        Assert.Equal((opened.CastsToKill * 20) + (30 / lands), opened.ManaPerKill, 9);

        // a kind that regenerates takes more casts than its health alone
        var still = slave with { Vitals = slave.Vitals with { HealthPerSecond = 0 } };
        var mending = slave with { Vitals = slave.Vitals with { HealthPerSecond = 5 } };
        Assert.True(KindRating.Of(her, mending).Best.CastsToKill > KindRating.Of(her, still).Best.CastsToKill);
        Assert.Equal(KindRating.NoBoltTodo, KindRating.Of(her with { Bolts = [] }, slave).Unrated);
    }

    /// <summary>
    /// Her line is chosen as the simulator's kill chooses her spell (tools/fight-sim Rank.cs, <c>Ranking.Bolts</c>): the two that do the most damage a second, then the faster kill. Three made-up spells that each kill in
    /// one hit: the third by damage a second is the quickest to cast, and is not her line.
    /// </summary>
    [Fact]
    public void Her_line_is_the_faster_kill_of_the_two_that_do_the_most_damage_a_second()
    {
        var slave = Bestiary.All.Where(k => k.Identity.Name == "Tusker Slave").OrderBy(k => k.Wcid).First();
        var fire = RatingElements.IndexOf("fire");
        var one = (int)Math.Ceiling(slave.Vitals.MaxHealth!.Value / Bestiary.ResistOf(slave.Wcid, "fire")); // a roll that takes its whole health
        var her = RatingFixtures.Synthetic() with
        {
            Vulnerabilities = [],
            Bolts =
            [
                new BoltLine(fire, 5, 1, "big", 8 * one, 8 * one, 200, 1.0, 20, 3.0),
                new BoltLine(fire, 5, 2, "mid", 4 * one, 4 * one, 200, 1.0, 10, 3.0),
                new BoltLine(fire, 5, 3, "quick", 2 * one, 2 * one, 200, 1.0, 10, 2.0),
            ],
        };
        Span<BoltRating> lines = new BoltRating[KindRating.MostLines];
        var all = lines[..KindRating.AllLines(her, slave, lines)].ToArray();
        Assert.Equal(3, all.Length);
        Assert.All(all, l => Assert.Equal(1 / l.LandChance, l.CastsToKill, 9)); // one hit that lands kills
        Assert.Equal(["big", "mid", "quick"], all.OrderByDescending(l => l.DamagePerSecond(0)).Select(l => l.Bolt.Name));
        Assert.Equal("quick", all.OrderBy(l => l.SecondsPerKill).First().Bolt.Name);

        // "quick" is third by damage a second and out, though it would kill soonest; of "big" and "mid", which kill in the same seconds, the one that costs less mana stands
        var best = KindRating.Of(her, slave).Best;
        Assert.Equal("mid", best.Bolt.Name);
        Assert.True(all.Single(l => l.Bolt.Name == "quick").SecondsPerKill < best.SecondsPerKill);

        // without "mid", "big" and "quick" are the two, and the quicker kill of them stands
        Assert.Equal("quick", KindRating.Of(her with { Bolts = [her.Bolts[0], her.Bolts[2]] }, slave).Best.Bolt.Name);

        // an opener that makes the kill no shorter is not her line: one hit kills already
        var opener = new VulnerabilityLine(fire, 5, 0, "opener", 2.0, 200, 1.0, 30, 3.0);
        var opened = KindRating.Of(her with { Vulnerabilities = [opener] }, slave);
        Assert.False(opened.Best.Vulnerable);
        Assert.Equal(6, opened.Lines);
    }

    /// <summary>
    /// The level 81 sheet on the Nubilous Golem beside <c>pwsh -File tools\fight-sim.ps1 matchup "Nubilous Golem" --explain --her-sheet &lt;repo&gt;\cache\dungeon-fit\runs\Qwinnie\cf796d6a0ea7\sheet.json</c> (2026-11-30), whose
    /// table reads: Alset's Coil 166.4 a cast, 2.05 casts, 6.9 s and 18.3 mana a kill; Lightning Bolt VI 142.0, 2.45, 8.1 and 12.8; Frost Bolt VI 120.4, 2.87, 9.4 and 14.7; Flame Bolt VI nothing; a cast 3.36 s; 4,351 experience a
    /// second of casting. The rating is held to ruling 8's 10 % on the seconds a kill.
    /// </summary>
    [RequiresDatsFact]
    public void The_level_81_sheet_on_the_Nubilous_Golem_beside_the_simulator()
    {
        var her = RatingFixtures.Level81(fixture.Dats);
        var golem = Bestiary.Find(RatingFixtures.Golem)!;
        Span<BoltRating> lines = new BoltRating[KindRating.MostLines];
        var count = KindRating.AllLines(her, golem, lines);
        Assert.Equal(her.Bolts.Length, count);
        var all = lines[..count].ToArray();
        (string Name, double Cast, double Casts, double Seconds, double Mana)[] simulator =
        [
            ("Alset's Coil", 166.4, 2.05, 6.9, 18.3),
            ("Lightning Bolt VI", 142.0, 2.45, 8.1, 12.8),
            ("Frost Bolt VI", 120.4, 2.87, 9.4, 14.7),
            ("Acid Stream VI", 113.2, 2.98, 9.8, 15.5),
            ("Force Bolt VI", 14.2, 20.98, 69.2, 109.1),
        ];
        foreach (var s in simulator)
        {
            var line = all.Single(l => l.Bolt.Name == s.Name);
            var cast = line.MeanHit * line.LandChance * line.CastChance;
            output.WriteLine($"{s.Name}: a cast {cast:0.#} (simulator {s.Cast}), casts a kill {line.CastsToKill:0.##} ({s.Casts}), seconds {line.SecondsPerKill:0.##} ({s.Seconds}), mana {line.ManaPerKill:0.#} ({s.Mana})");
            Assert.InRange(cast / s.Cast, 0.99, 1.01);
            Assert.InRange(line.CastsToKill / s.Casts, 0.95, 1.05);
            Assert.InRange(line.SecondsPerKill / s.Seconds, 0.95, 1.05);
            Assert.InRange(line.ManaPerKill / s.Mana, 0.93, 1.07);
        }

        Assert.False(all.Single(l => l.Bolt.Name == "Flame Bolt VI").Kills);
        var rating = KindRating.Of(her, golem);
        Assert.Equal("Alset's Coil", rating.Best.Bolt.Name);
        Assert.Equal(3.36, rating.Best.Bolt.CastSeconds, 2);
        output.WriteLine($"best: {rating.Best.Bolt.Name}, {rating.Best.XpPerSecond:0} experience a second (simulator 4,351)");
        Assert.InRange(rating.Best.XpPerSecond / 4351, 0.95, 1.05);
    }

    /// <summary>Rating a kind allocates nothing: the game asks it many times a second.</summary>
    [Fact]
    public void Rating_a_kind_allocates_nothing()
    {
        var her = RatingFixtures.Synthetic();
        var kind = Bestiary.Find(RatingFixtures.Golem)!;
        var kept = 0.0;
        AllocationAssert.Nothing(() => kept += KindRating.Of(her, kind).Best.SecondsPerKill);
        Assert.True(kept > 0);
    }

    /// <summary>
    /// The dungeon ranking's need, without the clock: every kind of the bestiary rated against one sheet, her bolts on it and its damage on her, twice. The first pass derives each kind's attack times from the dats; the second reads
    /// the same timing back for every kind and gives the same ratings. The wall-clock bound on the second pass is <see cref="KindRatingTimingTests"/>'.
    /// </summary>
    [RequiresDatsFact]
    public void Every_kind_of_the_bestiary_is_rated_against_one_sheet_and_the_second_pass_reads_the_derived_times_back()
    {
        var her = RatingFixtures.Level81(fixture.Dats);
        var times = CreatureAttackTimes.For(fixture.Dats);
        var kinds = Bestiary.All.ToArray();
        var first = KindRatingTimingTests.Pass(her, kinds, times, CreaturePaces.For(fixture.Dats));
        var timed = kinds.Where(k => k.Timing is not null).ToArray(); // a kind with no attack in the table is the named fallback, made at each read
        var derived = timed.Select(k => times.Of(k.Wcid, k.Identity.Name)).ToArray();
        var second = KindRatingTimingTests.Pass(her, kinds, times, CreaturePaces.For(fixture.Dats));
        output.WriteLine($"{kinds.Length} kinds, {timed.Length} with an attack, {her.Bolts.Length} bolts: {second.Rated} rated");
        Assert.True(first.Rated > 0);
        Assert.True(timed.Length > 0);
        Assert.Equal((first.Rated, first.Incoming), (second.Rated, second.Incoming));
        Assert.All(Enumerable.Range(0, timed.Length), i => Assert.Same(derived[i], times.Of(timed[i].Wcid, timed[i].Identity.Name)));
    }
}

/// <summary>
/// The rating's wall-clock bound, apart from <see cref="KindRatingTests"/> so that a filter on that class does not run it: <c>Tier=Timing</c>, only meaningful on a quiet machine, run by the lead alone (docs/development.md, "Timing and
/// known-failure traits").
/// </summary>
public sealed class KindRatingTimingTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    /// <summary>
    /// The dungeon ranking's need: every kind of the bestiary rated against one sheet, her bolts on it and its damage on her, in under a second. The first pass derives each kind's attack times from the dats (cached after); the
    /// second is the rating alone, and is timed.
    /// </summary>
    [RequiresDatsFact]
    [Trait("Tier", "Timing")]
    public void Every_kind_of_the_bestiary_is_rated_against_one_sheet_in_under_a_second()
    {
        var her = RatingFixtures.Level81(fixture.Dats);
        var times = CreatureAttackTimes.For(fixture.Dats);
        var paces = CreaturePaces.For(fixture.Dats);
        var kinds = Bestiary.All.ToArray();
        var first = Pass(her, kinds, times, paces);
        var second = Pass(her, kinds, times, paces);
        output.WriteLine($"{kinds.Length} kinds, {her.Bolts.Length} bolts: {second.Rated} rated. Her bolts on every kind {second.Bolts.TotalMilliseconds:0} ms; every kind's damage on her {second.OnHer.TotalMilliseconds:0} ms (the first pass, deriving the attack times from the dats: {first.Bolts.TotalMilliseconds:0} ms and {first.OnHer.TotalMilliseconds:0} ms)");
        Assert.True(second.Bolts + second.OnHer < TimeSpan.FromSeconds(1), $"{second.Bolts + second.OnHer}");
    }

    /// <summary>One pass over <paramref name="kinds"/>: how many her bolts rate, the sum of their damage on her a second, and the time each half took.</summary>
    internal static (int Rated, double Incoming, TimeSpan Bolts, TimeSpan OnHer) Pass(HerSheet her, CreatureCapabilities[] kinds, CreatureAttackTimes times, CreaturePaces paces)
    {
        var (rated, incoming) = (0, 0.0);
        var clock = Stopwatch.StartNew();
        foreach (var kind in kinds)
        {
            rated += KindRating.Of(her, kind).Rated ? 1 : 0;
        }

        var bolts = clock.Elapsed;
        clock.Restart();
        foreach (var kind in kinds)
        {
            incoming += Incoming.Of(her, kind, times, paces).PerSecond;
        }

        return (rated, incoming, bolts, clock.Elapsed);
    }
}

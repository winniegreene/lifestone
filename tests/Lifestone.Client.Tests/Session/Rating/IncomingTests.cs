using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Tests;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Rating;

/// <summary>A creature's damage on her (docs/rating.md, "Its damage on her"): the pieces on a synthetic sheet, and the Nubilous Golem's three numbers that disagreed beside the simulator's.</summary>
public sealed class IncomingTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    /// <summary>ACE rounds a hit on her to a whole number (<c>Player.TakeDamage</c>, Player_Combat.cs:422 @95ef426d); the mean of an even hit after that rounding, against the same hit sampled finely.</summary>
    [Theory]
    [InlineData(0.47, 1.9)] // the level 81 fixture's strike on her chest: 1.26, not the unrounded 1.19
    [InlineData(0.0, 0.4)]
    [InlineData(0.5, 1.5)]
    [InlineData(2.0, 2.0)]
    [InlineData(3.2, 17.9)]
    [InlineData(40.0, 160.0)]
    public void A_rounded_hit_s_mean_is_the_fine_sample_s(double low, double high)
    {
        const int Steps = 200_000;
        var sum = 0.0;
        for (var i = 0; i < Steps; i++)
        {
            sum += Math.Floor(low + ((high - low) * (i + 0.5) / Steps) + 0.5);
        }

        Assert.Equal(sum / Steps, Incoming.RoundedMean(low, high), 3);
    }

    /// <summary>
    /// One creature with a pinned attack timing on the synthetic sheet: the strikes through ACE's evade roll (<c>DamageEvent.GetEvadeChance</c>, DamageEvent.cs:386-397) on her Melee Defense times her weapon's modifier, her armour
    /// and resistance (<c>DamageEvent.DoCalculateDamage</c>); the spells through ACE's resist roll and her resistance; the total is <see cref="AttackTiming.PerSecondOn"/>'s on the mean hit that lands.
    /// </summary>
    [Fact]
    public void The_strikes_and_spells_of_a_pinned_timing_on_the_synthetic_sheet()
    {
        var her = RatingFixtures.Synthetic() with { MeleeDefenceMod = 1.2 };
        var golem = Bestiary.Find(RatingFixtures.Golem)!;
        var bolt = golem.Offence.Spells.First(s => s.Name == "Lightning Bolt IV");
        var timing = new AttackTiming(RatingFixtures.Golem, golem.Identity.Name, 4.0, 0.75, 1, [new SpellAttack(bolt.Id, bolt.Name, 0.25, 80, 105, bolt.Element, null) { CasterSkill = 240 }], "pinned") { AttackSkill = 260 };
        var incoming = Incoming.Of(her, golem, CreatureAttackTimes.Fixed([timing]), CreaturePaces.None);

        var hitter = golem.Offence.Hitter;
        var factor = 0.25 * 0.5; // the synthetic sheet's armour on every part times its resistance
        var lands = Bestiary.SkillChance(260, 200 * 1.2);
        var plain = Incoming.RoundedMean(FightLines.MaxHit(hitter) * (1 - hitter.DVar) * factor, FightLines.MaxHit(hitter) * factor);
        var critical = Math.Round(FightLines.CriticalHit(hitter) * factor);
        var mean = ((1 - hitter.CriticalChance) * plain) + (hitter.CriticalChance * critical);
        Assert.Equal(0.75 / 4.0 * lands, incoming.Melee.HitsPerSecond, 12);
        Assert.Equal(mean, incoming.Melee.MeanHit, 9);
        Assert.Equal(critical, incoming.Melee.LargestHit);
        Assert.Equal(mean * 0.75 / 4.0 * lands, incoming.Melee.PerSecond, 9);
        Assert.Equal(0x4u, incoming.DamageType); // it strikes with bludgeon alone (the bestiary's hitter)

        var resisted = Bestiary.SkillChance(240, 220);
        Assert.Equal(0.25 / 4.0 * resisted, incoming.Spells.HitsPerSecond, 12);
        // one projectile of a cast strikes her (Incoming.OneProjectile): the spell's own range from the bestiary's row to the timing's top, the critical's add in the mean
        var oneCast = (((bolt.BaseIntensity + 105) / 2.0) + (AttackTimings.MagicCriticalChance * AttackTimings.MagicCriticalAdd * 105)) * 0.5;
        Assert.Equal(oneCast * 0.25 / 4.0 * resisted, incoming.Spells.PerSecond, 9);
        Assert.Equal(105 * 0.5 * (1 + AttackTimings.MagicCriticalAdd), incoming.Spells.LargestHit, 9);
        Assert.Equal(incoming.Melee.PerSecond + incoming.Spells.PerSecond, incoming.PerSecond, 12);

        // the sizes: the p95 hit lies in the spell's range (the spells are over 5 in 100 of the hits that land here), over every strike
        Assert.True(incoming.Spells.HitsPerSecond / incoming.HitsPerSecond > 1 - Incoming.P95);
        Assert.InRange(incoming.P95Hit, incoming.Melee.LargestHit, incoming.Spells.LargestHit);
        Assert.Equal(incoming.HitsPerSecond * incoming.P95Hit, incoming.AtP95PerSecond, 12);
        Assert.True(incoming.AtP95PerSecond > incoming.PerSecond);
        Assert.True(incoming.VariancePerSecond > 0 && incoming.Melee.Variance > 0 && incoming.Spells.Variance > 0);

        // no dats: no pace, so it is taken to keep up; its wake reach is its own range
        Assert.Null(incoming.PaceMetresPerSecond);
        Assert.Null(incoming.KeepsPace(her.RunSpeed!.Value));
        Assert.Equal(Bestiary.OwnAwarenessMetres(RatingFixtures.Golem), incoming.WakeMetres);
        Assert.Equal(120, Trivial.ExposureSeconds(120, incoming, her.RunSpeed));

        // without a strike that lands it is its spells alone; with her resistances gone it is twice
        var unprotected = Incoming.Of(her with { Resistance = RatingFixtures.Uniform(1.0) }, golem, CreatureAttackTimes.Fixed([timing]), CreaturePaces.None);
        Assert.Equal(incoming.Spells.PerSecond * 2, unprotected.Spells.PerSecond, 9);
        var kept = 0.0;
        AllocationAssert.Nothing(() => kept += Incoming.Of(her, golem, timing, CreaturePaces.None).PerSecond); // with the timing kept: CreatureAttackTimes.Of allocates a closure a call
        Assert.True(kept > 0);
    }

    /// <summary>The stack's bound of a spell book holds every kind's.</summary>
    [Fact]
    public void No_kind_s_spell_book_is_longer_than_the_bound()
    {
        var longest = Bestiary.All.MaxBy(k => k.Offence.Spells.Count)!;
        output.WriteLine($"the longest spell book: {longest.Identity.Name} ({longest.Wcid}), {longest.Offence.Spells.Count} spells");
        Assert.True(longest.Offence.Spells.Count <= Incoming.MostSpells);
    }

    /// <summary>
    /// The Nubilous Golem's damage on her, the three numbers that disagreed (CreatureSkills' note: the client 4.3 a second each, the simulator 0.8 to 1.5, her hits 3.6 a second for a pack, live 2026-11-17 10:42:05 UTC).
    /// <list type="bullet">
    /// <item>On the level 81 sheet, beside <c>pwsh -File tools\fight-sim.ps1 matchup "Nubilous Golem" --explain --her-sheet &lt;repo&gt;\cache\dungeon-fit\runs\Qwinnie\cf796d6a0ea7\sheet.json</c> (2026-11-30): 15.9 strikes a
    /// minute of which 5.4 land (evade chance 0.659) at a mean 1.7, 0.16 a second; its spells 0.02 a second; 0.17 a second all together.</item>
    /// <item>On the sheet of 2026-11-17 (<c>DerivedIncomingTests</c>: fight-sim's <c>matchup 23082 --explain</c> of that day, 1.53 a second a golem, a strike 5.2 on the mean): the rating's own strike and spell sizes in place
    /// of the simulator's pinned ones.</item>
    /// <item>The live 3.6 a second was one hit of 36 in the guard's 10 s window, 2.4 s after five golems woke: no rate. A Lightning Bolt IV's plain top through the buff bot's protection is 105 x 0.35 = 36.75, and the rating's
    /// largest plain spell hit says the same.</item>
    /// <item>The client's 4.3 was every strike and spell landing with her buffs lapsed (10:40:43 to 10:41:18): no number of a sheet, and not reproduced.</item>
    /// </list>
    /// </summary>
    [RequiresDatsFact]
    public void The_Nubilous_Golem_on_her_beside_the_simulator_s_numbers()
    {
        var golem = Bestiary.Find(RatingFixtures.Golem)!;
        var times = CreatureAttackTimes.For(fixture.Dats);
        var paces = CreaturePaces.For(fixture.Dats);
        var timing = times.Of(RatingFixtures.Golem, golem.Identity.Name);

        // the simulator's numbers are its attacks on her as she stands, with nothing of its laid on her: the rating is asked at a fight's first instant
        var now = Incoming.Of(RatingFixtures.Level81(fixture.Dats), golem, times, paces, FightExposure.Opening);
        output.WriteLine($"level 81 sheet: {timing.HitsPerSecond * 60:0.#} strikes a minute (simulator 15.9), {now.Melee.HitsPerSecond * 60:0.#} land (5.4), mean {now.Melee.MeanHit:0.##} (1.7), strikes {now.Melee.PerSecond:0.###}/s (0.16), spells {now.Spells.PerSecond:0.###}/s (0.02), all {now.PerSecond:0.###}/s (0.17); p95 hit {now.P95Hit:0.#}, largest {now.LargestHit:0.#} (simulator's biggest single loss 36: a plain spell)");
        Assert.InRange(timing.HitsPerSecond * 60 / 15.9, 0.9, 1.1);
        Assert.Equal(0.659, 1 - (now.Melee.HitsPerSecond / timing.HitsPerSecond), 2);
        Assert.InRange(now.Melee.MeanHit / 1.7, 0.9, 1.1);
        Assert.InRange(now.PerSecond / 0.17, 0.85, 1.15); // ruling 8's bar on the damage taken a second
        // its Drain Health Other IV is in the rating's spells: a quarter of her health through her natural resistance, to 100 (the spell table's proportion and transfer_Cap of spell 1240). The simulator's
        // 0.02 a second holds none of it: ACE's own cast of a creature's health drain takes nothing from her offline (fight-sim matchup 38144, 2026-11-30: Drain Health Other VI lands 0 %). Not resolved
        Assert.InRange(now.Spells.PerSecond, 0.015, 0.03);
        Assert.True(now.Derived);
        Assert.Equal(0x4u, now.DamageType);

        // its pace against hers: fight-sim's creature 23082 has Run 90 and scale 1; she outruns it, so on a walk it is on her only until she has opened its wake reach
        var her = RatingFixtures.Level81(fixture.Dats);
        Assert.NotNull(now.PaceMetresPerSecond);
        Assert.False(now.KeepsPace(her.RunSpeed!.Value));
        Assert.Equal(now.WakeMetres / (her.RunSpeed.Value - now.PaceMetresPerSecond.Value), Trivial.ExposureSeconds(600, now, her.RunSpeed), 9);
        output.WriteLine($"its pace {now.PaceMetresPerSecond:0.##} m/s against her {her.RunSpeed:0.##} m/s; it wakes at {now.WakeMetres:0.#} m (fight-sim: sees a player at 17 m): on her {Trivial.ExposureSeconds(600, now, her.RunSpeed):0.#} s of a walk");

        var then = Incoming.Of(RatingFixtures.Ladder57(), golem, times, paces);
        var plainSpell = golem.Offence.Spells.Where(s => s.BaseIntensity > 0).Max(s => s.BaseIntensity + s.Variance) * 0.35;
        output.WriteLine($"2026-11-17 sheet: {then.PerSecond:0.###}/s a golem (simulator 1.53; the client then 4.3 with her buffs lapsed and every attack landing), strikes {then.Melee.PerSecond:0.###}/s at a mean {then.Melee.MeanHit:0.##} (simulator 5.2), spells {then.Spells.PerSecond:0.###}/s; five of them {5 * then.PerSecond:0.##}/s (live: one hit of 36 in 10 s, read as 3.6/s); its largest plain spell hit {plainSpell:0.##}");
        Assert.InRange(then.PerSecond / 1.53, 0.85, 1.15);
        Assert.InRange(then.Melee.MeanHit / 5.2, 0.85, 1.15);
        Assert.Equal(36.75, plainSpell, 2);
    }
}

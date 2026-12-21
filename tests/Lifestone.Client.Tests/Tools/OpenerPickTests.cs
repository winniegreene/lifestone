using DatReaderWriter.Enums;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Magic;
using Lifestone.Data.Tests;
using Lifestone.FightSim;

namespace Lifestone.Client.Tests.Tools;

/// <summary>
/// The simulator's opener (docs/fight-sim.md, "The opener"): <c>tools/fight-sim/OpenerPick.cs</c>, compiled into this project too. A synthetic mage with the Flame Bolt VI in hand and Fire Vulnerability Other in her book, against a
/// target whose health alone changes: the client's own decider opens where the vulnerability's saving over the target's health beats its cost, and the fight's own level and tries follow.
/// </summary>
public sealed class OpenerPickTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private static readonly IReadOnlyList<ProfileSpell> FireVulnerability = ArenaProfile.ExtraNamed("Fire Vulnerability Other")!.Spells;
    private static readonly uint FlameBoltVI = WarSpellData.BoltLineIds["fire"][5];
    private static readonly uint FlameArcVI = ArenaProfile.Lines.Single(l => l.Name == "Flame Arc").Spells[5].Id;
    private static readonly uint FlameStreakVI = ArenaProfile.Lines.Single(l => l.Name == "Flame Streak").Spells[5].Id;

    [RequiresDatsFact]
    public void Abode_openers_follow_the_meter_on_the_level_twenty_loadout()
    {
        // Abode level 20, gear and skill sheet 403. game-console.txt on 2026-12-21 UTC
        // at 05:49:16.428, 05:49:31.332 and 05:49:43.361. First opener proof at 05:49:36.443.
        var tables = HerTables.FromDats(fixture.Dats, string.Empty);
        var bolt = WarSpellData.BoltLineIds["fire"][3];
        var four = FireVulnerability[3].Id;
        var book = new HashSet<uint> { bolt, four, FireVulnerability[1].Id };
        var spells = book.ToDictionary(id => id, id => tables.Spell(id)!);
        var read = new HerRead("abode", 20)
        {
            WarMagic = 231, LifeMagic = 231, ManaConversion = 158, ManaConversionMod = 167.0 / 158,
            HealthMax = 133, StaminaMax = 216, ManaMax = 247, CasterMastered = true, Knows = book.Contains,
        };
        var her = HerSheet.Build(read, tables);
        var body = new RatedBody(her.Name, her.Level) { WarInitPlusRanks = 92 };
        var kind = Lifestone.Client.Session.Creatures.Bestiary.Find(22520)!;
        var numbers = KindNumbers.For(kind.Wcid, kind);
        var facts = Facts(numbers.MaxHealth!.Value) with
        {
            Wcid = kind.Wcid, TargetMagicDefense = numbers.MagicDefence!.Value, Spells = spells, Rows = tables.Debuffs,
            Knows = book.Contains, Vitals = (her.HealthMax, her.StaminaMax, her.ManaMax), WarSkill = her.WarMagic,
            LifeSkill = her.LifeMagic, LifeInitPlusRanks = 92, WarInitPlusRanks = 92, ManaConversion = read.ManaConversion,
            Caster = CasterWar.OfWhole(0, null, _ => her.DamageRating, true, "mastered"), DamageRating = her.DamageRating,
        };
        Assert.Equal((1 << 2) | (1 << 4), OpenerPick.Snapshot(facts, bolt, null, 1).VulnerabilityLevels);
        Check(double.NaN, double.NaN, 10.7, null);
        Check(3.01, double.NaN, 2.2, four);
        Check(3.01, 5.11, 2.2, null);

        void Check(double cycle, double opener, double distance, uint? expected)
        {
            var observed = facts with { BoltCastSeconds = cycle, DebuffCastSeconds = opener, Distance = distance };
            var sim = OpenerPick.Decide(observed, bolt, null, 1, out var why);
            Assert.True(sim?.SpellId == expected, why);
            var sheet = her with { CastCycles = her.CastCycles.SetItem(bolt, cycle).SetItem(four, opener) };
            var attack = RatedSpotHer.AttackFor(sheet, body, kind, tables);
            Assert.Equal(bolt, attack.Bolt.SpellId);
            Assert.Equal(expected, attack.Opener?.SpellId);
            var rated = KindRating.Hunt(sheet, kind, default, attack);
            Assert.Equal(expected.HasValue, rated.Best.Vulnerable);
        }
    }

    /// <summary>The least skill at which a spell of <paramref name="power"/> casts at the fight's chance.</summary>
    private static uint Bar(uint power)
    {
        var skill = power;
        while (GearCasts.Chance(skill, power) < OpenerPick.CastChance)
        {
            skill++;
        }

        return skill;
    }

    private static readonly Dictionary<uint, SpellInfo> Table = new[]
    {
        WorldActionRig.Spell(FlameBoltVI, SpellType.Projectile) with { Name = "Flame Bolt VI", Power = 250, BaseMana = 30, School = MagicSchool.WarMagic },
        WorldActionRig.Spell(FlameArcVI, SpellType.Projectile) with { Name = "Flame Arc VI", Power = 250, BaseMana = 30, School = MagicSchool.WarMagic },
        WorldActionRig.Spell(FlameStreakVI, SpellType.Projectile) with { Name = "Flame Streak VI", Power = 250, BaseMana = 30, School = MagicSchool.WarMagic, BaseRangeConstant = 50 },
    }.Concat(FireVulnerability.Select(s => WorldActionRig.Spell(s.Id, SpellType.Enchantment) with { Name = s.Name, Power = s.Power, BaseMana = 30, School = MagicSchool.LifeMagic, BaseRangeConstant = 20 })).ToDictionary(s => s.Id);

    private static OpenerFacts Facts(double health, Func<uint, bool>? knows = null) => new()
    {
        WarSkill = Bar(SpellPlan.WarLinePowers[5]), // the cap is VI
        LifeSkill = Bar(FireVulnerability[5].Power), // Fire Vulnerability Other VI casts at the fight's chance
        CreatureSkill = 0,
        CreatureTrained = false,
        ManaConversion = 0,
        MeleeDefense = 0,
        Vitals = (300, 300, 400),
        DamageRating = 1.0,
        TargetName = "Stand-in",
        TargetMaxHealth = health,
        TargetMagicDefense = 100,
        TargetHealthDrainResistance = 1.0,
        Spells = Table,
        Knows = knows ?? Table.ContainsKey,
        Rows = DebuffRows.Standard,
    };

    [Fact]
    public void A_target_with_much_health_is_opened_with_the_bolt_s_element_at_the_cap_s_level()
    {
        var choice = OpenerPick.Decide(Facts(5000), FlameBoltVI, null, 1.0, out var why);

        Assert.NotNull(choice);
        Assert.Equal(DebuffKind.FireVulnerability, choice.Kind);
        Assert.Equal(FireVulnerability[5].Id, choice.SpellId);
        Assert.True(choice.AllIn < choice.BoltAllIn, why);
    }

    [Fact]
    public void One_bolt_finishes_without_an_opener_but_a_scored_vulnerability_can_win_below_half()
    {
        Assert.Null(OpenerPick.Decide(Facts(100), FlameBoltVI, null, 1.0, out _));
        Assert.NotNull(OpenerPick.Decide(Facts(5000), FlameBoltVI, null, 0.4, out _));
    }

    [Fact]
    public void Flight_does_not_lengthen_the_bolt_cycle_and_life_range_limits_the_opener()
    {
        var contact = OpenerPick.Decide(Facts(5000), FlameBoltVI, null, 1.0, out _);
        var inRange = Facts(5000) with { Distance = 16 };
        var snapshot = OpenerPick.Snapshot(inRange, FlameBoltVI, null, 1);
        Assert.NotNull(snapshot.Roll);
        Assert.True(snapshot.BoltFlightSeconds > 0);
        var atRange = OpenerPick.Decide(inRange, FlameBoltVI, null, 1.0, out _);
        Assert.NotNull(contact);
        Assert.NotNull(atRange);
        Assert.Equal(contact.BoltAllIn, atRange.BoltAllIn, 8);
        Assert.Equal(contact.AllIn, atRange.AllIn, 8);
        Assert.Null(OpenerPick.Decide(inRange with { Distance = 21 }, FlameBoltVI, null, 1.0, out _));
    }

    [RequiresDatsFact]
    public void The_priced_levels_respect_the_book_pack_and_mana_before_the_decision()
    {
        var five = FireVulnerability[4].Id;
        var six = FireVulnerability[5].Id;
        var facts = Facts(5000, id => id == five || id == six || id == FlameBoltVI) with
        {
            Rows = HerTables.FromDats(fixture.Dats, string.Empty).Debuffs,
            ShortOf = spell => spell.Id == six ? "missing component" : null,
        };
        Assert.Equal(1 << 5, OpenerPick.Snapshot(facts, FlameBoltVI, null, 1).VulnerabilityLevels);
        Assert.Equal(five, OpenerPick.Decide(facts, FlameBoltVI, null, 1, out _)?.SpellId);
        var empty = facts with { Vitals = (300, 300, 0) };
        Assert.Equal(0, OpenerPick.Snapshot(empty, FlameBoltVI, null, 1).VulnerabilityLevels);
        Assert.Null(OpenerPick.Decide(empty, FlameBoltVI, null, 1, out _));
    }

    /// <summary>
    /// The war pick's shapes with the fire line in hand (FightScenario.WarBuildOptions, WarOptionOf): the decider picks the streak where the war pick's seconds beat the bolt's (FightPicker.Decide's war move), which it
    /// does only as a finisher (WarSpellPicker.Evaluate: a streak at a target over WarPickSettings.StreakFinisherFraction is not offered).
    /// </summary>
    [Theory]
    [InlineData(0.05, "Flame Streak VI")]
    [InlineData(1.0, null)]
    public void The_streak_is_a_finisher(double fraction, string? war)
    {
        WarOption Option(uint id, string family) => FightScenario.WarOptionOf(Table[id], family, WarSpellData.TryGet(id, out var row) ? row : throw new InvalidOperationException("no projectile row"), 0);
        var facts = Facts(1000) with { WarOptions = [Option(FlameBoltVI, "Flame Bolt"), Option(FlameStreakVI, "Flame Streak")] };

        var choice = OpenerPick.Choose(facts, FlameBoltVI, null, fraction, opens: false);

        Assert.Null(choice.Opener);
        Assert.Equal(war, choice.War?.Name);
    }

    [Fact]
    public void No_opener_without_the_line_in_her_book_or_with_a_bolt_of_no_line()
    {
        Assert.Null(OpenerPick.Decide(Facts(5000, id => id == FlameBoltVI), FlameBoltVI, null, 1.0, out _));
        Assert.Null(OpenerPick.Decide(Facts(5000), FlameArcVI, null, 1.0, out _)); // an arc's element is not read: no vulnerability is scored
        Assert.NotNull(OpenerPick.Decide(Facts(5000), FlameArcVI, "fire", 1.0, out _)); // a fire shape rides the fire line
    }

    /// <summary>The rule (FightScenario.DebuffCastOnBoltFooting): a measured opener counts only beside a measured bolt; otherwise the seed, the bolt's gesture and the overhead.</summary>
    [Theory]
    [InlineData(double.NaN, false, double.NaN)]
    [InlineData(double.NaN, true, double.NaN)]
    [InlineData(4.51, false, double.NaN)]
    [InlineData(4.51, true, 4.51)]
    public void A_measured_debuff_cast_counts_only_beside_a_measured_bolt(double measured, bool boltMeasured, double expected)
    {
        var seed = FightScenario.DebuffCastSeed(new WarPickSettings());

        Assert.Equal(double.IsNaN(expected) ? seed : expected, FightScenario.DebuffCastOnBoltFooting(measured, boltMeasured, new WarPickSettings()), 12);
    }

    /// <summary>
    /// The decider's cast seconds (FightScenario.FillSnapshot): the bolt's measured cycle with the flight when the simulator gives one, and the measured opener's beside it. A dearer opener cast opens later: at the least health
    /// an opener as long as the bolt opens, the Golem's measured 4.51 s does not.
    /// </summary>
    [Fact]
    public void The_decider_reads_the_measured_debuff_cast_seconds_beside_the_measured_bolt()
    {
        const double Bolt = 3.0;
        var seeded = OpenerPick.Snapshot(Facts(5000), FlameBoltVI, null, 1.0);
        var measured = OpenerPick.Snapshot(Facts(5000) with { DebuffCastSeconds = 4.51, BoltCastSeconds = Bolt, Distance = 15 }, FlameBoltVI, null, 1.0);
        WarSpellData.TryGet(FlameBoltVI, out var row);
        double? least = null;
        for (var health = 200.0; health <= 5000 && least is null; health += 25)
        {
            if (OpenerPick.Decide(Facts(health) with { DebuffCastSeconds = Bolt, BoltCastSeconds = Bolt }, FlameBoltVI, null, 1.0, out _) is not null)
            {
                least = health;
            }
        }

        Assert.Equal(FightScenario.DebuffCastSeed(new WarPickSettings()), seeded.DebuffCastSeconds, 12);
        Assert.Equal(4.51, measured.DebuffCastSeconds, 12);
        Assert.Equal(Bolt + (15 / row.SpeedMetresPerSecond), measured.BoltCastSeconds, 12);
        Assert.NotNull(least);
        Assert.Null(OpenerPick.Decide(Facts(least.Value) with { DebuffCastSeconds = 4.51, BoltCastSeconds = Bolt }, FlameBoltVI, null, 1.0, out _));
    }

    /// <summary>
    /// The opener's cost and the bolts it saves are priced on one footing (FightScenario.DebuffCastOnBoltFooting). A measured opener cast holds ACE's whole cast with FinishCast's 1 s wait; the bolt's estimate is its gesture
    /// and the overhead, which leave that wait out. Beside an estimated bolt a measured opener is read as the seed, so it opens wherever the seed opens.
    /// </summary>
    /// <param name="measured">The opener's measured seconds a cast.</param>
    [Theory]
    [InlineData(3.73)] // ACE's whole cast of Inferno's Gift with FinishCast's wait: fight-sim cast "Inferno's Gift", her level-90 build
    [InlineData(4.51)] // the live opener on the Nubilous Golem, try to proof (docs/fight-sim.md, "The opener")
    public void A_measured_opener_beside_an_estimated_bolt_opens_where_the_seed_opens(double measured)
    {
        for (var health = 200.0; health <= 5000; health += 25)
        {
            var seeded = OpenerPick.Decide(Facts(health), FlameBoltVI, null, 1.0, out _);
            var withMeasure = OpenerPick.Decide(Facts(health) with { DebuffCastSeconds = measured }, FlameBoltVI, null, 1.0, out var why);

            Assert.True(seeded is null == withMeasure is null, $"{health} health: the seed {(seeded is null ? "keeps the bolt" : "opens")}, the measured {measured} s {why}");
        }
    }

    [RequiresDatsFact]
    public void A_lower_level_that_wins_on_cost_is_cast_even_when_the_highest_level_is_available()
    {
        var facts = Facts(5000) with { Rows = HerTables.FromDats(fixture.Dats, string.Empty).Debuffs };
        Assert.Null(OpenerPick.Decide(facts with { ShortOf = _ => "empty" }, FlameBoltVI, null, 1, out _));
        for (var hp = 200; hp <= 5000; hp += 10)
        {
            var snapshot = OpenerPick.Snapshot(facts, FlameBoltVI, null, hp / 5000.0);
            var picker = new FightPicker(Lifestone.Client.Diagnostics.NullLogSink.Instance, "test") { Rows = facts.Rows };
            var pick = picker.Decide(in snapshot, 0);
            if (pick.Kind == Lifestone.Client.Session.Mage.FightMoveKind.Debuff && pick.Level < 6)
            {
                Assert.True((snapshot.VulnerabilityLevels & (1 << 6)) != 0);
                var choice = OpenerPick.Decide(facts, FlameBoltVI, null, hp / 5000.0, out _);
                Assert.Equal(FireVulnerability[pick.Level - 1].Id, choice?.SpellId);
                return;
            }
        }

        Assert.Fail("No cheaper tier found on the fire line.");
    }

    /// <summary>One cast of the opener settled as CastAttempt settles it (OpenerPick.Step): the fight steps it cast by cast, and Tries is its loop.</summary>
    [Theory]
    [InlineData(false, false, 0, 0, true, true, 0, 0)] // landed
    [InlineData(true, false, 0, 0, false, false, 1, 0)] // a fizzle, cast again
    [InlineData(true, false, 2, 0, true, false, 3, 0)] // the third fizzle: past the two retries
    [InlineData(false, true, 1, 1, false, false, 1, 2)] // a second resist, cast again
    [InlineData(false, true, 0, 2, true, false, 0, 3)] // the third resist ends it
    public void One_opener_cast_is_settled_by_the_fight_s_rules(bool fizzled, bool resisted, int fizzles, int resists, bool done, bool landed, int fizzlesAfter, int resistsAfter)
    {
        var (f, r) = (fizzles, resists);

        var step = OpenerPick.Step(OpenerPick.Rules, ref f, ref r, fizzled, resisted);

        Assert.Equal((done, landed, fizzlesAfter, resistsAfter), (step.Done, step.Landed, f, r));
    }

    /// <summary>The opener's casts under the fight's rules (3 tries: two fizzles and two resists pressed again), each cast one draw for the fizzle and one for the resist.</summary>
    [Theory]
    [InlineData(1.0, 1.0, new[] { 0.0, 0.0 }, 1, 0, true)]
    [InlineData(0.0, 1.0, new[] { 0.5, 0.5, 0.5 }, 3, 3, false)]
    [InlineData(1.0, 0.0, new[] { 0.5, 0.5, 0.5, 0.5, 0.5, 0.5 }, 3, 0, false)]
    [InlineData(0.5, 0.5, new[] { 0.9, 0.1, 0.9, 0.9, 0.1, 0.1 }, 4, 2, true)]
    [InlineData(0.5, 0.5, new[] { 0.9, 0.9, 0.1, 0.9, 0.1, 0.9, 0.1, 0.9 }, 5, 2, false)]
    public void The_tries_are_the_fight_s(double castChance, double landChance, double[] draws, int casts, int fizzles, bool landed)
    {
        var at = 0;

        var (n, f, hit) = OpenerPick.Tries(OpenerPick.Rules, castChance, landChance, () => draws[at++]);

        Assert.Equal((casts, fizzles, landed), (n, f, hit));
        Assert.Equal(draws.Length, at);
    }
}

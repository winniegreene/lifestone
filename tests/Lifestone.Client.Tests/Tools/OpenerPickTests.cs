using DatReaderWriter.Enums;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Magic;
using Lifestone.FightSim;

namespace Lifestone.Client.Tests.Tools;

/// <summary>
/// The simulator's opener (docs/fight-sim.md, "The opener"): <c>tools/fight-sim/OpenerPick.cs</c>, compiled into this project too. A synthetic mage with the Flame Bolt VI in hand and Fire Vulnerability Other in her book, against a
/// target whose health alone changes: the client's own decider opens where the vulnerability's saving over the target's health beats its cost, and the fight's own level and tries follow.
/// </summary>
public sealed class OpenerPickTests
{
    private static readonly IReadOnlyList<ProfileSpell> FireVulnerability = ArenaProfile.ExtraNamed("Fire Vulnerability Other")!.Spells;
    private static readonly uint FlameBoltVI = WarSpellData.BoltLineIds["fire"][5];
    private static readonly uint FlameArcVI = ArenaProfile.Lines.Single(l => l.Name == "Flame Arc").Spells[5].Id;
    private static readonly uint FlameStreakVI = ArenaProfile.Lines.Single(l => l.Name == "Flame Streak").Spells[5].Id;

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
    }.Concat(FireVulnerability.Select(s => WorldActionRig.Spell(s.Id, SpellType.Enchantment) with { Name = s.Name, Power = s.Power, BaseMana = 30, School = MagicSchool.LifeMagic })).ToDictionary(s => s.Id);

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

    [Theory]
    [InlineData(100.0, 1.0)] // one bolt kills it: the vulnerability saves less than it costs
    [InlineData(5000.0, 0.4)] // under half its health (TryBeginOpener's rule)
    public void No_opener_where_the_fight_casts_none(double health, double fraction)
    {
        Assert.Null(OpenerPick.Decide(Facts(health), FlameBoltVI, null, fraction, out _));
    }

    /// <summary>FillSnapshot puts the target's distance in the bolt's cast seconds as its flight (FightPicker.FillBolt): every bolt pays it and the vulnerability once, so a target opened at range is not opened at contact.</summary>
    [Fact]
    public void The_target_s_distance_opens_where_contact_does_not()
    {
        double? least = null;
        for (var health = 200.0; health <= 5000 && least is null; health += 25)
        {
            if (OpenerPick.Decide(Facts(health) with { Distance = 16 }, FlameBoltVI, null, 1.0, out _) is not null)
            {
                least = health;
            }
        }

        Assert.NotNull(least);
        Assert.Null(OpenerPick.Decide(Facts(least.Value), FlameBoltVI, null, 1.0, out _));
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

    /// <summary>The level floor (ChooseOpenerLevel's shortOf, LevelFloor.ShortOf over her pack): a level her pack does not pay for is passed for the one below it, and none paid for casts none.</summary>
    [Fact]
    public void The_opener_s_level_is_one_her_pack_pays_for()
    {
        var six = FireVulnerability[5];
        var facts = Facts(5000) with { ShortOf = info => info.Id == six.Id ? "a scarab the pack does not hold" : null };

        Assert.Equal(six.Id, OpenerPick.VulnerabilityFor(Facts(5000), "fire")!.Id);
        Assert.Equal(FireVulnerability[4].Id, OpenerPick.VulnerabilityFor(facts, "fire")!.Id);
        Assert.Null(OpenerPick.VulnerabilityFor(Facts(5000) with { ShortOf = _ => "nothing held" }, "fire"));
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

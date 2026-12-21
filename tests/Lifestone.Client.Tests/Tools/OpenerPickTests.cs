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
    private static readonly uint FlameBoltV = WarSpellData.BoltLineIds["fire"][4];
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
        WorldActionRig.Spell(FlameBoltVI, SpellType.Projectile) with { Name = "Flame Bolt VI", Power = 250, BaseMana = 30, School = MagicSchool.WarMagic, BaseRangeConstant = 50 },
        WorldActionRig.Spell(FlameBoltV, SpellType.Projectile) with { Name = "Flame Bolt V", Power = 200, BaseMana = 25, School = MagicSchool.WarMagic, BaseRangeConstant = 50 },
        WorldActionRig.Spell(FlameArcVI, SpellType.Projectile) with { Name = "Flame Arc VI", Power = 250, BaseMana = 30, School = MagicSchool.WarMagic },
        WorldActionRig.Spell(FlameStreakVI, SpellType.Projectile) with { Name = "Flame Streak VI", Power = 250, BaseMana = 30, School = MagicSchool.WarMagic, BaseRangeConstant = 50 },
    }.Concat(FireVulnerability.Select((s, i) => WorldActionRig.Spell(s.Id, SpellType.Enchantment) with
    {
        Name = s.Name, Power = s.Power, BaseMana = (uint)(10 * (i + 1)), School = MagicSchool.LifeMagic, BaseRangeConstant = 50,
    })).ToDictionary(s => s.Id);

    private static readonly DebuffRows Rows = DebuffRows.FromSpellTable(Table, out _);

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
        Rows = Rows,
    };

    // Level 44, Tusker Barracks, 12:38:04 UTC on 2026-12-21. The book held II, IV, V and VI.
    // fight-sim matchup 1629 --distance 4.8 --in-hand fire supplies the sheet and ACE cast cycles.
    private static OpenerFacts Guard() => Facts(400, id => id == FlameBoltVI || id == FireVulnerability[1].Id ||
        id == FireVulnerability[3].Id || id == FireVulnerability[4].Id || id == FireVulnerability[5].Id) with
    {
        WarSkill = 313, LifeSkill = 312, ManaConversion = 226, DamageRating = 1.05, TargetMagicDefense = 244,
        Distance = 4.8, BoltCastSeconds = 3.30, DebuffCastSeconds = 3.33,
    };

    [Fact]
    public void A_guard_gets_the_winning_IV_even_though_V_is_castable_and_VI_is_known()
    {
        var facts = Guard();
        var pick = OpenerPick.Decide(facts, FlameBoltVI, null, 1, out var why);
        Assert.True(pick is not null, why);
        Assert.Equal(FireVulnerability[3].Id, pick.SpellId);
        var snapshot = OpenerPick.Snapshot(facts, FlameBoltVI, null, 1);
        Assert.Equal((1 << 2) | (1 << 4) | (1 << 5), snapshot.VulnerabilityLevels);
        Assert.NotNull(snapshot.Roll);

        var onlyIV = facts with { Knows = id => id == FlameBoltVI || id == FireVulnerability[3].Id };
        Assert.Equal(pick, OpenerPick.Decide(onlyIV, FlameBoltVI, null, 1, out _));
        var higher = OpenerPick.Decide(facts with { LifeSkill = Bar(FireVulnerability[5].Power) }, FlameBoltVI, null, 1, out _);
        Assert.Equal(FireVulnerability[5].Id, higher?.SpellId);
    }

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
    [InlineData(5000.0, 0.01)] // only a finishing shot remains
    public void No_opener_where_the_fight_casts_none(double health, double fraction)
    {
        Assert.Null(OpenerPick.Decide(Facts(health), FlameBoltVI, null, fraction, out _));
    }

    /// <summary>As in the live picker, only the last projectile's flight delays a kill. It is common to both plans.</summary>
    [Fact]
    public void Flight_is_not_charged_per_bolt_and_range_still_limits_the_opener()
    {
        var facts = Facts(5000);
        var near = OpenerPick.Decide(facts, FlameBoltVI, null, 0.4, out _);
        var far = OpenerPick.Decide(facts with { Distance = 16 }, FlameBoltVI, null, 0.4, out _);
        Assert.NotNull(near);
        Assert.NotNull(far);
        Assert.Equal(near.AllIn, far.AllIn, 10);
        Assert.Equal(near.BoltAllIn, far.BoltAllIn, 10);
        Assert.Null(OpenerPick.Decide(facts with { Distance = 51 }, FlameBoltVI, null, 1, out _));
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

        Assert.Equal(six.Id, OpenerPick.Decide(Facts(5000), FlameBoltVI, null, 1, out _)?.SpellId);
        Assert.Equal(FireVulnerability[4].Id, OpenerPick.Decide(facts, FlameBoltVI, null, 1, out _)?.SpellId);
        Assert.Null(OpenerPick.Decide(Facts(5000) with { ShortOf = _ => "nothing held" }, FlameBoltVI, null, 1, out _));
    }

    [Fact]
    public void A_tier_that_cannot_be_cast_cannot_pay_for_a_weaker_opener()
    {
        var facts = Guard() with { ShortOf = info => info.Id == FireVulnerability[1].Id ? null : "missing" };
        Assert.Null(OpenerPick.Decide(facts, FlameBoltVI, null, 1, out _));
        Assert.Null(OpenerPick.Choose(Guard(), FlameBoltVI, null, 1, true, mana: 0).Opener);
        Assert.Null(OpenerPick.Choose(Guard(), FlameBoltVI, null, 1, false).Opener);
    }

    [Fact]
    public void The_cheaper_bolt_must_finish_even_if_the_vulnerability_has_expired_on_arrival()
    {
        var guard = Guard();
        Assert.True(WarSpellData.TryGet(FlameBoltVI, out var row));
        var facts = guard with
        {
            WarOptions = [FightScenario.WarOptionOf(Table[FlameBoltVI], "Flame Bolt", row, 0)],
            Knows = id => id == FlameBoltV || guard.Knows(id),
            BoltCycle = _ => 3,
        };
        // At 122 health the live guard received Flame Bolt V through IV (12:38:11 UTC).
        FightChoice Finish(uint landed, double left) =>
            OpenerPick.Choose(facts, FlameBoltVI, null, 122.0 / 400, false, landed, remainingSeconds: left);
        Assert.Null(Finish(0, 0).War);
        Assert.Null(Finish(FireVulnerability[3].Id, 3.1).War);
        Assert.Equal(FlameBoltV, Finish(FireVulnerability[3].Id, 4).War?.Row.Id);
    }

    [Theory]
    [InlineData(false, false, 0, true, true)]
    [InlineData(true, false, 0, false, false)]
    [InlineData(false, true, 1, false, false)]
    [InlineData(false, true, 2, true, false)]
    [InlineData(true, false, 2, true, false)]
    public void Fizzles_and_resists_share_one_opener_budget(bool fizzled, bool resisted, int before, bool done, bool landed)
    {
        var attempts = before;
        Assert.Equal((done, landed), OpenerPick.Step(ref attempts, fizzled, resisted));
        Assert.Equal(before + 1, attempts);
    }
}

using DatReaderWriter.Enums;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Magic;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// M5 7 F10 (D90): the fight's one live picker. The situations use F11's illustrative level-80 mage (War 361, Life 351, Creature 351, Mana Conversion 258, Melee Defense 100), the bolt F9's data gives (Flame Bolt VI, mean 146.5, 2.3 s gesture,
/// 0.4 s overhead, 10 m of flight at 15 m/s), and the den's tuskers as the ground profile has them (Slave 400 health, Magic Defense 219 (M6 3 a2: ACE's current value, was the init level 200); Guard 400 health and Magic Defense 244, was 260 and 225).
/// </summary>
public sealed class FightPickerTests(ITestOutputHelper output)
{
    private const uint SlaveGuid = 0x80001234, GuardGuid = 0x80005678;

    private static FightSnapshot Slave(uint health = 300, uint healthMax = 300, uint allowed = 0) => new()
    {
        Health = health,
        HealthMax = healthMax,
        Stamina = 300,
        StaminaMax = 300,
        Mana = 300,
        ManaMax = 300,
        WarSkill = 361,
        LifeSkill = 351,
        CreatureSkill = 351,
        ManaConversion = 258,
        MeleeDefense = 100,
        DebuffLevel = 6,
        AllowedDebuffs = allowed,
        DrainLevels = 1 << 6,
        TargetGuid = SlaveGuid,
        TargetName = "Tusker Slave",
        TargetHealthFraction = 1.0,
        TargetMaxHealth = 400,
        TargetMagicDefense = 219,
        Distance = 10,
        LineClear = true,
        BoltName = "Flame Bolt VI",
        BoltLevel = 6,
        BoltMeanDamage = 146.5,
        BoltCastSeconds = 2.3 + 0.4 + (10 / 15.0),
        BoltBaseMana = 30,
        BoltPower = 250,
        DebuffCastSeconds = 2.7,
    };

    [Fact]
    public void A_known_low_drain_can_win_only_when_its_whole_heal_fits_and_the_target_allows_it()
    {
        var p = Picker(new Recording(), healRate: 0.2, incoming: 0);
        var spell = WorldActionRig.Spell(DrainPicker.LevelI, SpellType.Transfer) with
        {
            Name = "Drain Health Other I", School = MagicSchool.LifeMagic, Power = 1, BaseMana = 10,
        };
        p.Rows = DebuffRows.FromSpellTable(new Dictionary<uint, SpellInfo> { [spell.Id] = spell }, out _);
        var s = Slave(health: 200);
        s.TargetMaxHealth = 160;
        s.DebuffLevel = 3;
        p.OfferDrain(ref s, 1, spell.Id);
        s.DrainTimings = new MeasuredHeals();
        var pick = p.Decide(in s, 1);
        Assert.Equal((FightMoveKind.DrainHealth, 1, 60u), (pick.Kind, pick.Level, pick.WholeGive));
        s.DrainTimings.NoteSeconds(spell.Name, 2.48);
        Assert.Equal(pick.AllIn + 1, p.Decide(in s, 1.5).AllIn, 6);
        s.Health = 241;
        Assert.Equal(FightMoveKind.Bolt, p.Decide(in s, 2).Kind);
        s.ClearDrains();
        p.OfferDrain(ref s, 1, spell.Id);
        Assert.False(s.OffersDrain(1));
        s.OfferDrain(1, true);
        s.Health = 200;
        s.TargetHealthDrainResistance = 0;
        Assert.Equal(FightMoveKind.Bolt, p.Decide(in s, 3).Kind);
        s.TargetHealthDrainResistance = 1;
        s.ClearDrains();
        Assert.Equal(FightMoveKind.Bolt, p.Decide(in s, 4).Kind);
    }

    [Fact]
    public void Flight_does_not_buy_a_vulnerability_and_a_low_roll_finisher_needs_none()
    {
        var s = Slave(allowed: FightPicker.Bit(DebuffKind.FireVulnerability));
        var p = Picker(new Recording());
        Assert.True(WarSpellData.TryGet(85, out var row));
        var roll = new BoltRoll(BoltElement.LineOf(row, s.BoltPower), (uint)s.WarSkill, VitalsPolicy.CritChance, 1);
        s.Roll = roll;
        s.VulnerabilityLevels = 1 << 6;
        s.TargetMaxHealth = 800;
        var near = p.Decide(in s, 1);
        Assert.Equal(FightMoveKind.Debuff, near.Kind);
        s.BoltFlightSeconds = 5;
        s.BoltCastSeconds += s.BoltFlightSeconds;
        var far = p.Decide(in s, 2);
        Assert.Equal(near.Kind, far.Kind);
        Assert.Equal(near.AllIn, far.AllIn, 6);
        s.VulnerabilityLevels = 0;
        Assert.Equal(FightMoveKind.Bolt, p.Decide(in s, 3).Kind);
        s.VulnerabilityLevels = 1 << 6;
        s.TargetHealthFraction = 0.1;
        Assert.True(roll.Finishes(80));
        Assert.False(roll.Finishes(120));
        Assert.Equal(FightMoveKind.Bolt, p.Decide(in s, 4).Kind);
    }

    [Fact]
    public void An_attack_drain_waits_for_a_finishing_bolt_only_if_the_vulnerability_lasts_until_impact()
    {
        var s = Slave(health: 240);
        s.TargetHealthFraction = 0.3; // 120 left, too much for the lowest ordinary hit without the vulnerability
        Assert.True(WarSpellData.TryGet(85, out var row));
        var roll = new BoltRoll(BoltElement.LineOf(row, s.BoltPower), (uint)s.WarSkill, VitalsPolicy.CritChance, 1);
        s.Roll = roll;
        s.BoltFlightSeconds = 1;
        Assert.False(roll.Finishes(120));
        Assert.True((roll with { Factor = 2 }).Finishes(120));
        var p = Picker(new Recording(), healRate: 0.2, incoming: 0);
        Assert.Equal(FightMoveKind.DrainHealth, p.Decide(in s, 1).Kind);
        p.NoteLanded(s.TargetGuid, DebuffKind.FireVulnerability, 2, 20);
        Assert.Equal(FightMoveKind.Bolt, p.Decide(in s, 2).Kind);
        Assert.Equal(FightMoveKind.DrainHealth, p.Decide(in s, 20 - s.BoltCastSeconds + 0.5).Kind);
    }

    private static FightSnapshot Guard()
    {
        var s = Slave();
        (s.TargetGuid, s.TargetName, s.TargetMaxHealth, s.TargetMagicDefense) = (GuardGuid, "Tusker Guard", 400, 244);
        return s;
    }

    /// <summary>A picker with the target hitting for 25 a second and the heal at 0.04 s a point (F11's illustrative rates); the dance at its 0.09 seed.</summary>
    private static FightPicker Picker(Recording log, double healRate = 0.04, double incoming = 25)
    {
        var p = new FightPicker(log, "fight");
        p.Rates.NoteIncoming(0, 0);
        p.Rates.NoteIncoming(1000, (long)(incoming * 1000));
        p.Rates.SeedHeal(healRate);
        return p;
    }

    [Fact]
    public void The_decide_line_shows_the_rings_measured_factor_only_while_the_ring_is_an_option()
    {
        var log = new Recording();
        var p = new FightPicker(log, "fight") { LogEveryDecision = true };
        p.Rates.NoteIncoming(0, 0);
        p.Rates.NoteIncoming(1000, 25_000);
        p.Rates.SeedHeal(0.04);
        var s = Slave();
        p.Decide(in s, clock: 10);
        Assert.DoesNotContain(log.Lines, l => l.Contains("ring factor", StringComparison.Ordinal));
        s.RingFactor = 0.6;
        p.Decide(in s, clock: 11);
        Assert.Contains(log.Lines, l => l.StartsWith("decide: ", StringComparison.Ordinal) && l.EndsWith(" | ring factor 0.60", StringComparison.Ordinal));
    }

    [Fact]
    public void A_Slave_at_full_health_gets_the_fire_vulnerability_then_bolts()
    {
        var log = new Recording();
        var p = Picker(log);
        var s = Slave(allowed: FightPicker.Bit(DebuffKind.FireVulnerability));

        var first = p.Decide(in s, clock: 10);
        Assert.Equal(FightMoveKind.Debuff, first.Kind);
        Assert.Equal(DebuffKind.FireVulnerability, first.Debuff);
        Assert.Equal(6, first.Level);
        Assert.True(first.AllIn < first.BoltAllIn, $"{first.AllIn} vs {first.BoltAllIn}");
        output.WriteLine($"[measure] f10 slave: vulnerability all-in {first.AllIn:0.00} s vs bolt {first.BoltAllIn:0.00} s");

        p.NoteLanded(SlaveGuid, DebuffKind.FireVulnerability, 2.5, 10 + 210);
        var next = p.Decide(in s, clock: 13);
        Assert.Equal(FightMoveKind.Bolt, next.Kind);
        Assert.Equal(2.5, p.VulnerabilityOn(SlaveGuid, 13));
        Assert.Equal(1.0, p.VulnerabilityOn(SlaveGuid, 10 + 211)); // lapsed: the ledger keeps ACE's duration

        // One line when the pick changes, in the brief's shape.
        Assert.Contains(log.Lines, l => l.StartsWith("pick: Fire Vulnerability Other VI on Tusker Slave 0x80001234 | all-in ", StringComparison.Ordinal) && l.Contains(" s vs bolt ", StringComparison.Ordinal) && l.Contains("| hit ", StringComparison.Ordinal) && l.Contains("| mana ", StringComparison.Ordinal) && l.Contains("| why ", StringComparison.Ordinal));
        Assert.Contains(log.Lines, l => l.StartsWith("pick: Flame Bolt VI on Tusker Slave", StringComparison.Ordinal));
        var lines = log.Lines.Count;
        p.Decide(in s, clock: 16);
        Assert.Equal(lines, log.Lines.Count); // never a line per repeated cast
    }

    /// <summary>
    /// The vulnerability scored is the bolt's element's (the owner's rule of 2026-11-26; r2 19:17:16 UTC: Fire Vulnerability Other VI at a Nubilous Golem, then Alset's Coil, a lightning bolt, at it). Every element vulnerability is
    /// allowed and known; the bolt's element picks the one that can win: a lightning bolt takes Lightning Vulnerability Other VI, a fire bolt Fire Vulnerability Other VI, and a bolt whose element is not read takes none.
    /// </summary>
    [Theory]
    [InlineData("electric", DebuffKind.LightningVulnerability, "Lightning Vulnerability Other VI")]
    [InlineData("fire", DebuffKind.FireVulnerability, "Fire Vulnerability Other VI")]
    [InlineData("acid", DebuffKind.AcidVulnerability, "Acid Vulnerability Other VI")]
    [InlineData(BoltElement.Unknown, null, null)]
    public void Only_the_vulnerability_of_the_bolts_element_is_scored(string element, DebuffKind? kind, string? spell)
    {
        var all = FightDebuffs.ElementVulnerabilities.Aggregate(0u, (bits, k) => bits | FightPicker.Bit(k));
        var s = Slave(allowed: all);
        s.BoltElement = element;
        var p = Picker(new Recording());

        var pick = p.Decide(in s, clock: 10);

        if (kind is null)
        {
            Assert.Equal(FightMoveKind.Bolt, pick.Kind);
            return;
        }

        Assert.Equal((FightMoveKind.Debuff, kind.Value, spell), (pick.Kind, pick.Debuff, pick.Spell));
        p.NoteLanded(SlaveGuid, kind.Value, 2.5, 10 + 210);
        Assert.Equal(FightMoveKind.Bolt, p.Decide(in s, clock: 13).Kind); // on now: the bolt follows
        Assert.Equal(1.0, p.VulnerabilityOn(SlaveGuid, 13, kind == DebuffKind.FireVulnerability ? DebuffKind.ColdVulnerability : DebuffKind.FireVulnerability)); // another element's is not on it
    }

    [Fact]
    public void A_Guard_bolts()
    {
        var log = new Recording();
        var p = Picker(log);
        var s = Guard(); // the den's Guard names no opener: the profile allows no debuff on it (F8, the owner)

        var pick = p.Decide(in s, clock: 1);
        Assert.Equal(FightMoveKind.Bolt, pick.Kind);
        Assert.Equal(pick.BoltAllIn, pick.AllIn);
        Assert.Equal("Flame Bolt VI", pick.Spell);
    }

    [Fact]
    public void A_hurt_mage_and_a_healthy_target_pick_the_drain_as_an_attack_when_it_beats_the_bolt()
    {
        var log = new Recording();
        var p = Picker(log);
        var hurt = Slave(health: 180); // 60%: over D88's floor (50%), so the picker decides
        var pick = p.Decide(in hurt, clock: 1);
        Assert.Equal(FightMoveKind.DrainHealth, pick.Kind);
        Assert.Equal(6, pick.Level);
        Assert.True(pick.AllIn < pick.BoltAllIn);
        output.WriteLine($"[measure] f10 drain attack at 180/300: all-in {pick.AllIn:0.00} s vs bolt {pick.BoltAllIn:0.00} s");

        // At full health ACE scales the drain to nothing: the bolt.
        var full = Slave();
        Assert.Equal(FightMoveKind.Bolt, p.Decide(in full, clock: 2).Kind);

        // Not offered (mana under the floor, out of range): never picked.
        var unpaid = Slave(health: 180);
        unpaid.ClearDrains();
        Assert.Equal(FightMoveKind.Bolt, p.Decide(in unpaid, clock: 3).Kind);
    }

    [Fact]
    public void Weakness_is_never_picked_at_400_health_and_the_log_says_once_why()
    {
        var log = new Recording();
        var p = Picker(log);
        var s = Slave(allowed: FightPicker.Bit(DebuffKind.Weakness) | FightPicker.Bit(DebuffKind.Imperil));
        (s.TargetStrength, s.TargetEndurance, s.TargetQuickness, s.TargetCoordination, s.TargetFocus, s.TargetSelf) = (210, 300, 180, 200, 70, 60);
        (s.TargetAttackSkill, s.TargetSwingSeconds, s.TargetPowerupSeconds) = (287, 1.2, 2.5);

        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(FightMoveKind.Bolt, p.Decide(in s, clock: i).Kind);
        }

        Assert.Single(log.Lines, l => l.StartsWith("pick: Weakness Other VI does not win here", StringComparison.Ordinal));
        Assert.Single(log.Lines, l => l.StartsWith("pick: Imperil Other VI never wins: Imperil lowers armour level", StringComparison.Ordinal));

        // With no attributes from any source the attribute debuffs are skipped, named once.
        var log2 = new Recording();
        var p2 = Picker(log2);
        var bare = Slave(allowed: FightPicker.Bit(DebuffKind.Weakness));
        p2.Decide(in bare, clock: 1);
        p2.Decide(in bare, clock: 2);
        Assert.Single(log2.Lines, l => l.Contains("TODO(f10-target-attributes): Weakness", StringComparison.Ordinal));
    }

    [Fact]
    public void A_debuff_that_reads_the_attack_skill_is_skipped_by_name_while_the_attributes_alone_serve_the_others_M6_3_a2()
    {
        // The profile gives attributes (FightPicker.FillTargetStats) but no attack skill: Weakness is skipped by its own TODO, once; Bafflement and Frailty read the attributes alone and are not skipped.
        var log = new Recording();
        var p = Picker(log);
        var s = Slave(allowed: FightPicker.Bit(DebuffKind.Weakness) | FightPicker.Bit(DebuffKind.Bafflement) | FightPicker.Bit(DebuffKind.Frailty));
        (s.TargetStrength, s.TargetEndurance, s.TargetQuickness, s.TargetCoordination, s.TargetFocus, s.TargetSelf) = (210, 300, 180, 200, 70, 60);
        p.Decide(in s, clock: 1);
        p.Decide(in s, clock: 2);
        Assert.Single(log.Lines, l => l.Contains("TODO(m6-target-attack-skill): Weakness", StringComparison.Ordinal));
        Assert.DoesNotContain(log.Lines, l => l.Contains("TODO(f10-target-attributes)", StringComparison.Ordinal));
    }

    [Fact]
    public void Drain_Stamina_refills_the_stamina_when_it_beats_Revitalize_Self()
    {
        var log = new Recording();
        var p = Picker(log);
        var drain = FightDebuffs.Find(DebuffKind.DrainStaminaOther, 6)!.Value;
        var revitalizeMana = Lifestone.Client.Session.Casting.ManaConversionModel.ExpectedCost(70, 250, 258);
        var revitalizeGain = BuffStatMods.Revitalize.Single(r => r.Id == 1182).Boost; // Revitalize Self VI: 80

        var s = Slave();
        (s.Stamina, s.TargetStamina) = (100, 400); // the mage short of stamina, a tusker full of it
        Assert.True(p.StaminaDrainWins(in s, in drain, revitalizeGain, 1.0, revitalizeMana, out var drainRate, out var revitalizeRate), $"{drainRate} vs {revitalizeRate}");
        output.WriteLine($"[measure] f10 stamina: drain {drainRate:0.0} a second vs Revitalize Self {revitalizeRate:0.0}");

        // A target with little stamina left gives less than Revitalize Self: the order's Revitalize stands.
        s.TargetStamina = 60;
        Assert.False(p.StaminaDrainWins(in s, in drain, revitalizeGain, 1.0, revitalizeMana, out _, out _));

        // And it is never an attack (F11: -2.5 s): the decision never picks it.
        var attack = Slave();
        (attack.Stamina, attack.TargetStamina, attack.AllowedDebuffs) = (100, 400, FightPicker.Bit(DebuffKind.DrainStaminaOther));
        Assert.Equal(FightMoveKind.Bolt, p.Decide(in attack, clock: 1).Kind);
    }

    [Fact]
    public void The_measured_yield_scales_the_stamina_drains_score_and_the_gain_if_it_lands_is_reported_M5_7_F15_7_F4()
    {
        var p = Picker(new Recording());
        var drain = FightDebuffs.Find(DebuffKind.DrainStaminaOther, 6)!.Value;
        var s = Slave();
        (s.Stamina, s.TargetStamina) = (100, 400);
        p.StaminaDrainWinsMeasured(in s, in drain, 80, 1.0, 20, 1.0, out var full, out _, out var gain);
        p.StaminaDrainWinsMeasured(in s, in drain, 80, 1.0, 20, 0.25, out var quarter, out _, out var gain2);
        Assert.True(gain > 0);
        Assert.Equal(gain, gain2, 6);
        Assert.Equal(full * 0.25, quarter, 6);
    }

    [Fact]
    public void The_measured_rates_move_the_pick()
    {
        // A little hurt (40 missing) and nothing hitting, the Slave at a quarter (100): Drain Health Other VI's whole give there, 30 for the 40 it takes, fits (M6 drain fits). With the heal cheap, the bolt; once the measured heal is
        // dear, the drain (its 30 points are worth more than its cast). At the full Slave its whole give of 112 does not fit the 40, and the drain waits however dear the heal (docs/session.md section 126).
        var log = new Recording();
        var p = Picker(log, healRate: 0.005, incoming: 0);
        var s = Slave(health: 260);
        s.TargetHealthFraction = 0.25;
        Assert.Equal(30u, FightPicker.DrainWholeGive(in s, FightDebuffs.Find(DebuffKind.DrainHealthOther, 6)!.Value));
        Assert.Equal(FightMoveKind.Bolt, p.Decide(in s, clock: 1).Kind);

        for (var i = 0; i < 20; i++)
        {
            p.Rates.NoteHeal(12, 60); // 0.2 s a health point measured
        }

        Assert.Equal(0.2, p.Rates.SecondsPerHealth, 3);
        Assert.Equal(FightMoveKind.DrainHealth, p.Decide(in s, clock: 2).Kind);
        var little = Slave(health: 260);
        Assert.Equal(FightMoveKind.Bolt, p.Decide(in little, clock: 3).Kind);

        // The dance's rate starts at its seed and follows the landed dances.
        Assert.Equal(FightRates.SeedSecondsPerMana, p.Rates.SecondsPerMana);
        p.Rates.NoteDance(9, 60);
        Assert.Equal(0.15, p.Rates.SecondsPerMana, 6);
        p.Rates.NoteDance(3, 60);
        Assert.Equal(0.15 + (FightRates.Weight * (0.05 - 0.15)), p.Rates.SecondsPerMana, 6);
        p.Rates.NoteDance(0, 60); // ignored
        p.Rates.NoteDance(5, -3); // ignored
        Assert.Equal(2, p.Rates.ManaSamples);
    }

    [Fact]
    public void A_war_option_that_kills_faster_is_picked_and_a_tie_keeps_the_bolt()
    {
        var log = new Recording();
        var p = Picker(log);
        var s = Slave();
        (s.WarName, s.WarLevel, s.WarSeconds, s.WarBoltSeconds, s.WarMana) = ("Cassius' Ring of Fire", 6, 9.4, 10.1, 10.9);
        var ring = p.Decide(in s, clock: 1);
        Assert.Equal(FightMoveKind.War, ring.Kind);
        Assert.Equal("Cassius' Ring of Fire", ring.Spell);
        Assert.Equal(ring.BoltAllIn * 9.4 / 10.1, ring.AllIn, 6);

        s.WarSeconds = 10.1;
        Assert.Equal(FightMoveKind.Bolt, p.Decide(in s, clock: 2).Kind);
    }

    [Fact]
    public void Missing_data_keeps_the_bolt_with_one_loud_TODO_and_picks_are_counted_for_the_verdict()
    {
        var log = new Recording();
        var p = Picker(log);
        var s = Slave(allowed: FightPicker.Bit(DebuffKind.FireVulnerability));
        s.TargetMaxHealth = 0;
        Assert.True(double.IsNaN(p.Decide(in s, clock: 1).AllIn));
        p.Decide(in s, clock: 2);
        Assert.Single(log.Lines, l => l.StartsWith("TODO(f10-picker-data)", StringComparison.Ordinal));

        Assert.Equal("picks=none", p.Field());
        p.Count("Flame Bolt VI");
        p.Count("Fire Vulnerability Other VI");
        p.Count("Flame Bolt VI");
        p.Count("Cassius' Ring of Fire");
        Assert.Equal("picks=Flame_Bolt_VI:2,Fire_Vulnerability_Other_VI:1,Cassius_Ring_of_Fire:1", p.Field());
    }

    [Fact]
    [Trait("Tier", "Timing")] // m6-alloc-flake-fightpicker: a zero-byte allocation count (failed once under the parallel suite, passes alone: tiered JIT and the other tests on the thread pool)
    public void A_decision_allocates_nothing()
    {
        var log = new Recording();
        var p = Picker(log);
        var s = Slave(health: 200, allowed: FightPicker.Bit(DebuffKind.FireVulnerability) | FightPicker.Bit(DebuffKind.Weakness));
        (s.WarName, s.WarSeconds, s.WarBoltSeconds) = ("Flame Streak VI", 14.8, 10.1);
        p.Decide(in s, clock: 1); // the notes and the first pick line are written once
        var clock = 2.0;
        AllocationAssert.Nothing(() =>
        {
            p.Decide(in s, clock: clock++); // one decision a window: a short window rarely holds another test's GC (the suite runs in parallel)
            p.Count("Flame Bolt VI");
        });
    }

    [Fact]
    public void Under_the_drain_floor_the_fight_casts_the_drain_and_the_verdict_counts_the_picks()
    {
        var r = new FightManaTests.Rig(mana: 400, stamina: 200, knowsDrain: true, lifeMagicRanks: 300) { HitsToKill = 40 };
        r.Caster.HealthPerCast = 40;
        r.Caster.ManaRegenPerSecond = 20;
        r.AddTusker();
        r.R.H.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out _, out var max);
        r.Caster.SetHealth(max * 30 / 100); // under D88's 50% floor

        var scenario = r.Scenario();
        r.Run(scenario, 40, 0.1, () => scenario.Drains >= 1 && r.BoltAnswers.Any());

        Assert.Contains(r.Caster.Answered.Select(a => a.Spell), DrainPicker.Ids.Contains);
        var verdict = scenario.VerdictFields();
        Assert.Matches(@" picks=[^ ]*Drain_Health_Other[^ ]*:\d+", verdict);
        Assert.Contains(" picks=", verdict, StringComparison.Ordinal);
        output.WriteLine(verdict);
    }

    // --- M6 1 f: the picker by band ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------

    /// <summary>The rows with Fire Vulnerability Other I to V from a SpellTable of the dat's ids and powers.</summary>
    private static DebuffRows LowRows()
    {
        var table = new Dictionary<uint, SpellInfo>();
        foreach (var spell in ArenaProfile.ExtraNamed("Fire Vulnerability Other")!.Spells.Take(5))
        {
            table[spell.Id] = WorldActionRig.Spell(spell.Id, SpellType.Enchantment) with { Name = spell.Name, School = MagicSchool.LifeMagic, Power = spell.Power, BaseMana = 10, Duration = spell.DurationSeconds };
        }

        return DebuffRows.FromSpellTable(table, out _);
    }

    /// <summary>A level-20 band mage (War 160, Life 150) with Flame Bolt III against a 250-health creature of Magic Defense 60, the plan cap III.</summary>
    private static FightSnapshot Band(uint known)
    {
        var s = Slave(allowed: FightPicker.Bit(DebuffKind.FireVulnerability));
        (s.WarSkill, s.LifeSkill, s.CreatureSkill, s.ManaConversion, s.MeleeDefense) = (160, 150, 0, 60, 40);
        (s.DebuffLevel, s.BookRead, s.KnownDebuffs) = (3, true, known);
        s.ClearDrains();
        (s.TargetName, s.TargetMaxHealth, s.TargetMagicDefense) = ("Drudge Skulker", 250, 60);
        (s.BoltName, s.BoltLevel, s.BoltMeanDamage, s.BoltCastSeconds, s.BoltBaseMana, s.BoltPower) = ("Flame Bolt III", 3, 46, 2.9, 15, 125);
        return s;
    }

    [Fact]
    public void A_band_mage_scores_and_picks_the_vulnerability_at_its_own_level_when_the_book_holds_it()
    {
        var log = new Recording();
        var p = Picker(log, healRate: 0.1, incoming: 5);
        p.Rows = LowRows();
        var s = Band(known: FightPicker.Bit(DebuffKind.FireVulnerability));
        var pick = p.Decide(in s, clock: 1);
        Assert.Equal((FightMoveKind.Debuff, DebuffKind.FireVulnerability, 3, "Fire Vulnerability Other III"), (pick.Kind, pick.Debuff, pick.Level, pick.Spell));
        Assert.DoesNotContain(log.Lines, l => l.Contains("f10-debuff-levels", StringComparison.Ordinal));
        Assert.Single(log.Lines, l => l.StartsWith("pick: Weakness Other III is skipped: the spellbook does not hold it", StringComparison.Ordinal) || l.StartsWith("pick: Weakness level III is skipped", StringComparison.Ordinal));
    }

    /// <summary>
    /// Try 5 (<c>cache/m6/sprint/run-fresh/one-window.log</c>, 2026-11-26 10:08:57 UTC): her book held Fire Vulnerability Other V under the fight's cap of VI, and the picker, reading VI alone, skipped the kind as unknown. The
    /// level scored is the highest the book holds up to the cap.
    /// </summary>
    [Fact]
    public void A_vulnerability_held_only_under_the_cap_is_scored_at_the_level_the_book_holds()
    {
        var log = new Recording();
        var p = Picker(log, healRate: 0.1, incoming: 5);
        p.Rows = LowRows();
        var s = Band(known: FightPicker.Bit(DebuffKind.FireVulnerability));
        s.KnownDebuffLevels = FightPicker.WithKnownLevel(0, DebuffKind.FireVulnerability, 2);

        var pick = p.Decide(in s, clock: 1);

        Assert.Equal(2, FightPicker.KnownLevel(in s, DebuffKind.FireVulnerability, 3));
        Assert.Equal(3, FightPicker.KnownLevel(in s, DebuffKind.Imperil, 3)); // no level recorded: the cap
        Assert.DoesNotContain(log.Lines, l => l.Contains("Fire Vulnerability Other III", StringComparison.Ordinal));
        Assert.True(pick.Spell == "Fire Vulnerability Other II" || log.Lines.Any(l => l.StartsWith("pick: Fire Vulnerability Other II ", StringComparison.Ordinal)), string.Join(" | ", log.Lines));
    }

    [Fact]
    public void A_vulnerability_the_book_lacks_is_skipped_by_name_once_and_the_bolt_goes_on()
    {
        var log = new Recording();
        var p = Picker(log, healRate: 0.1, incoming: 5);
        p.Rows = LowRows();
        var s = Band(known: 0);
        Assert.Equal(FightMoveKind.Bolt, p.Decide(in s, clock: 1).Kind);
        Assert.Equal(FightMoveKind.Bolt, p.Decide(in s, clock: 2).Kind);
        Assert.Single(log.Lines, l => l.StartsWith("pick: Fire Vulnerability Other III is skipped: the spellbook does not hold it or its school is not trained", StringComparison.Ordinal));
    }

    [Fact]
    public void Missing_data_is_named_once_per_kind_of_target_and_never_on_the_decide_line()
    {
        var log = new Recording();
        var p = new FightPicker(log, "fight") { LogEveryDecision = true };
        var s = Slave();
        s.TargetMaxHealth = 0;
        p.Decide(in s, clock: 1);
        p.Decide(in s, clock: 2);
        var g = Guard();
        g.TargetMaxHealth = 0;
        p.Decide(in g, clock: 3);
        p.Decide(in s, clock: 4);
        Assert.Equal(2, log.Lines.Count(l => l.StartsWith("TODO(f10-picker-data)", StringComparison.Ordinal)));
        Assert.Single(log.Lines, l => l.StartsWith("TODO(f10-picker-data): Tusker Guard: the target's maximum health", StringComparison.Ordinal));
        Assert.Equal(4, log.Lines.Count(l => l.StartsWith("decide:", StringComparison.Ordinal)));
        Assert.DoesNotContain(log.Lines, l => l.StartsWith("decide:", StringComparison.Ordinal) && l.Contains("TODO(", StringComparison.Ordinal));
    }

    [Fact]
    public void With_no_war_option_the_bolts_numbers_come_from_the_bolt_the_fight_casts_f10_picker_data()
    {
        var picker = new WarSpellPicker(new WarPickSettings());
        var s = new FightSnapshot();
        Assert.True(FightPicker.FillBolt(ref s, picker, 27, "Flame Bolt I", 5, 1, 70, 15, GearScore.MasteryBonus));
        Assert.Equal(("Flame Bolt I", 1, 5u, 1u), (s.BoltName, s.BoltLevel, s.BoltBaseMana, s.BoltPower));
        Assert.InRange(s.BoltMeanDamage, 23.5 * 1.05, 30); // (16 + 31) / 2 = 23.5, the skill bonus, the crit share and the rating of a caster she has mastered
        Assert.Equal(2.30 + 0.4 + 1.0, s.BoltCastSeconds, 6); // the gesture, the overhead and 15 m at 15 m/s

        var frost = new FightSnapshot();
        Assert.True(FightPicker.FillBolt(ref frost, picker, 71, "Frost Bolt III", 15, 125, 160, 5, 1.0)); // another element's bolt has its row (M6 1 f)
        Assert.Equal(3, frost.BoltLevel);

        var unknown = new FightSnapshot();
        Assert.False(FightPicker.FillBolt(ref unknown, picker, 9999, "Unknown Bolt", 10, 50, 100, 5, 1.0));
        Assert.Equal((0.0, "Unknown Bolt"), (unknown.BoltMeanDamage, unknown.BoltName)); // the damage stays unknown: the picker names it once
        Assert.True(unknown.BoltCastSeconds > 0);
    }

    /// <summary>r2b's numbers at level 10 on the picker's scale: Flame Bolt II's mean 44 at 87 %, 2.85 s; a Female Tusker of 95 health at 37 %.</summary>
    private static FightSnapshot Finisher(double fraction = 0.37, uint health = 24, bool unknown = false)
    {
        var s = Slave(health: health, healthMax: 49);
        (s.WarSkill, s.TargetMaxHealth, s.TargetMagicDefense) = (118, 95, 55); // the Magic Defense that reads the log's 87 %
        (s.BoltMeanDamage, s.BoltCastSeconds, s.TargetHealthFraction, s.TargetHealthUnknown) = (44, 2.85, fraction, unknown);
        return s;
    }

    private static IncomingRead Blows(params (double At, double Damage)[] blows)
    {
        var hits = new RecentHits();
        foreach (var (at, damage) in blows)
        {
            hits.Note(at, damage);
        }

        return hits.Read(blows[^1].At + 0.01);
    }

    private static readonly (double, double)[] R2bFirst = [(0.49, 7), (3.80, 18)];
    private static readonly (double, double)[] R2bSecond = [(3.80, 18), (5.27, 16)];

    [Fact]
    public void The_finishing_bolt_wins_at_r2bs_first_decision_the_mage_lives_through_the_cast_M6_7_Y()
    {
        var s = Finisher();
        var picker = new FightPicker(new Recording(), "t");
        var landing = FightDebuffs.Chance(s.WarSkill, s.TargetMagicDefense);
        var read = picker.Finishing(in s, Blows(R2bFirst), 7.04, 2.83, 0, 0);
        Assert.True(read.Wins);
        Assert.True(read.Survives);
        Assert.Equal((95 * 0.37, 44 * landing), (read.Remaining, read.Expected));
    }

    [Fact]
    public void The_finishing_bolt_wins_at_r2bs_second_decision_when_no_heal_can_save_her_M6_7_Y()
    {
        var s = Finisher(health: 8);
        var read = new FightPicker(new Recording(), "t").Finishing(in s, Blows(R2bSecond), 7.04, 2.83, 0, 0);
        Assert.True(read.Wins);
        Assert.False(read.Survives);
        Assert.False(read.HealSaves);
        Assert.Contains("no heal can save", read.Why, StringComparison.Ordinal);
    }

    [Fact]
    public void A_heal_that_saves_her_beats_a_bolt_she_would_not_live_through_M6_7_Y()
    {
        var s = Finisher(health: 12);
        var read = new FightPicker(new Recording(), "t").Finishing(in s, Blows(R2bSecond), 40, 0.5, 0, 0); // a half-second heal of 40 a second, before the next blow is due
        Assert.False(read.Wins);
        Assert.True(read.HealSaves);
    }

    [Fact]
    public void Health_a_bolt_does_not_take_or_a_health_not_known_or_one_the_projectiles_in_flight_take_is_no_finish_M6_7_Y()
    {
        var picker = new FightPicker(new Recording(), "t");
        var read = Blows(R2bFirst);
        var full = Finisher(fraction: 0.9);
        Assert.False(picker.Finishing(in full, read, 7, 2.8, 0, 0).Wins);
        var unknown = Finisher(fraction: 0.1, unknown: true);
        Assert.False(picker.Finishing(in unknown, read, 7, 2.8, 0, 0).Wins);
        var low = Finisher();
        Assert.False(picker.Finishing(in low, read, 7, 2.8, 44, 0).Wins);
    }

    [Fact]
    public void Our_vulnerability_on_the_target_counts_toward_the_finish_M6_7_Y()
    {
        var s = Finisher(fraction: 0.6); // 57 health: over the plain 44 at its chance
        var picker = new FightPicker(new Recording(), "t");
        var read = Blows(R2bFirst);
        Assert.False(picker.Finishing(in s, read, 7, 2.8, 0, 0).Wins);
        picker.NoteLanded(s.TargetGuid, DebuffKind.FireVulnerability, 2.0, 100);
        Assert.True(picker.Finishing(in s, read, 7, 2.8, 0, 0).Wins);
    }

    // --- M6 drain fits (docs/session.md section 126): a health drain is the fight's attack only when its whole give fits the health she is missing ---------------------------------------------------------------------

    /// <summary>
    /// Run 11 at 15:14:57.507 UTC (cache/m6/sprint/run11/step3-levelup.log, the Tusker Barracks): her health 230 of 245, mana 183 of 379, stamina 347 of 374; a Tusker Guard (400 health) the live model put at 56% (225), 2.4 m off;
    /// Drain Health Other VI and Vitality Siphon offered; her bolt Ilservian's Flame, mean hit 172 (the in-flight line at 15:14:57.398) and 2.48 s a cast (its landed line), 2.4 m at 15 m/s. The skills, the Guard's Magic Defense and the
    /// bolt's mana and power are this file's level-80 mage's. The decision there: <c>chosen DrainHealth Vitality Siphon 11.7 s vs bolt 12.8 s</c>, incoming 2.9 a second.
    /// </summary>
    private static FightSnapshot Run11(uint health = 230)
    {
        var s = Guard();
        (s.Health, s.HealthMax, s.Mana, s.ManaMax, s.Stamina, s.StaminaMax) = (health, 245, 183, 379, 347, 374);
        s.DebuffLevel = 7;
        s.DrainLevels = (1 << 6) | (1 << 7);
        (s.TargetHealthFraction, s.Distance) = (225 / 400.0, 2.4);
        (s.BoltName, s.BoltLevel, s.BoltMeanDamage, s.BoltCastSeconds) = ("Ilservian's Flame", 7, 172, 2.48 + (2.4 / 15.0));
        return s;
    }

    /// <summary>
    /// A picker logging every decision, hit at run 11's 2.9 a second, the heal at 0.7 s a point: dear enough that the cut drain's score beats the bolt, as it did live (the live rate is not on the decide line; on this file's mage the cut
    /// Vitality Siphon's net turns positive between 0.4 and 0.5 s a point).
    /// </summary>
    private static FightPicker Run11Picker(Recording log)
    {
        var p = Picker(log, healRate: 0.7, incoming: 2.9);
        p.LogEveryDecision = true;
        return p;
    }

    [Fact]
    public void M6_drain_fits_at_230_of_245_the_bolt_goes_not_Vitality_Siphon_VII_run_11()
    {
        var log = new Recording();
        var p = Run11Picker(log);
        var s = Run11();
        var siphon = FightDebuffs.Find(DebuffKind.DrainHealthOther, 7)!.Value;
        var six = FightDebuffs.Find(DebuffKind.DrainHealthOther, 6)!.Value;

        // The score alone still takes the drain, as it did live: the heal cut to her 15 missing and the take cut with it (ACE's scaling) beat the bolt.
        var cut = FightDebuffs.Evaluate(in siphon, p.TargetOf(in s, 1.0), p.CasterOf(in s, 1.0));
        Assert.True(cut.Pays, $"net {cut.NetSeconds:0.00} s");
        Assert.Equal(15.0, cut.ExpectedHeal / cut.Landing, 6);

        // ACE's transfer at the target: Vitality Siphon takes round(225 x 0.5) = 112 and gives round(112 x 0.5) = 56; VI takes 90 and gives 68. Neither fits the 15 she is missing.
        Assert.Equal(15u, FightPicker.MissingHealth(in s));
        Assert.Equal(56u, FightPicker.DrainWholeGive(in s, in siphon));
        Assert.Equal(68u, FightPicker.DrainWholeGive(in s, in six));

        var pick = p.Decide(in s, clock: 1);
        Assert.Equal(FightMoveKind.Bolt, pick.Kind);
        Assert.Equal("Ilservian's Flame", pick.Spell);
        Assert.Contains("a health drain waits", pick.Why, StringComparison.Ordinal);
        var decide = Assert.Single(log.Lines, l => l.StartsWith("decide: ", StringComparison.Ordinal));
        Assert.Contains(" Drain Health Other VI=waits (its whole give 68 is over the 15 health missing; not scored);", decide, StringComparison.Ordinal);
        Assert.Contains(" Vitality Siphon=waits (its whole give 56 is over the 15 health missing; not scored);", decide, StringComparison.Ordinal);
        Assert.Contains("| chosen Bolt Ilservian's Flame ", decide, StringComparison.Ordinal);
        Assert.Contains("| mage health 230/245,", decide, StringComparison.Ordinal);

        // Run 11's 219 of 245 at 15:02:12.256 (a Guard at 42%, 168 of 400): Vitality Siphon's whole give 42 is over the 26 missing: the bolt.
        var earlier = Run11(health: 219);
        earlier.TargetHealthFraction = 0.42;
        Assert.Equal(42u, FightPicker.DrainWholeGive(in earlier, in siphon));
        Assert.Equal(FightMoveKind.Bolt, p.Decide(in earlier, clock: 2).Kind);
    }

    [Theory]
    [InlineData(189u, 7)] // 56 missing: Vitality Siphon's whole give fits exactly; VI's 68 does not
    [InlineData(180u, 7)] // 65 missing: the same
    [InlineData(150u, 6)] // 95 missing: both fit, and the score takes VI (it gives more: 68 for its 90, against 56 for 112)
    public void M6_drain_fits_a_missing_health_that_holds_the_whole_give_takes_the_drain(uint health, int level)
    {
        var log = new Recording();
        var p = Run11Picker(log);
        var s = Run11(health);
        var pick = p.Decide(in s, clock: 1);
        Assert.Equal((FightMoveKind.DrainHealth, level), (pick.Kind, pick.Level));
        Assert.Equal(level == 7 ? 56u : 68u, pick.WholeGive); // the fight's check-before line reads it
        Assert.True(pick.WholeGive <= FightPicker.MissingHealth(in s));
        Assert.True(pick.AllIn < pick.BoltAllIn);
        var decide = Assert.Single(log.Lines, l => l.StartsWith("decide: ", StringComparison.Ordinal));
        Assert.Equal(level == 7, decide.Contains(" Drain Health Other VI=waits (its whole give 68 is over the ", StringComparison.Ordinal));
        Assert.DoesNotContain("Vitality Siphon=waits", decide, StringComparison.Ordinal);
    }

    [Fact]
    public void M6_drain_fits_reads_the_targets_drain_resistance_and_a_drain_not_offered_never_claims_the_wait()
    {
        var siphon = FightDebuffs.Find(DebuffKind.DrainHealthOther, 7)!.Value;
        var s = Run11();
        s.TargetHealthDrainResistance = 0.5; // the take is round(225 x 0.5 x 0.5) = 56 before the cap; the give round(56 x 0.5) = 28
        Assert.Equal(28u, FightPicker.DrainWholeGive(in s, in siphon));
        s.TargetHealthDrainResistance = 0; // an Armored Tusker's: ACE takes nothing
        Assert.Equal(0u, FightPicker.DrainWholeGive(in s, in siphon));

        var full = Run11();
        full.TargetHealthFraction = 1.0; // 400: the take is capped at 180, the give 90
        Assert.Equal(90u, FightPicker.DrainWholeGive(in full, in siphon));

        var log = new Recording();
        var p = Run11Picker(log);
        var unoffered = Run11();
        unoffered.ClearDrains();
        var pick = p.Decide(in unoffered, clock: 1);
        Assert.Equal(FightMoveKind.Bolt, pick.Kind);
        Assert.DoesNotContain("a health drain waits", pick.Why, StringComparison.Ordinal);
    }

    private sealed class Recording : ILogSink
    {
        public List<string> Lines { get; } = [];

        public bool IsEnabled(LogSeverity severity) => true;

        public void Write(LogSeverity severity, string category, string message, ReadOnlySpan<LogField> fields) => Lines.Add(message);
    }
}

using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// M6 sprint (m6-target-stamina-unread and f10-target-stamina, docs/session.md section 190), in the fight rig. Sprint runs 9-11: 22% of her appraisals of a Tusker Slave or Guard succeeded (2,695 of 12,204 and 1,970 of 9,211),
/// and a failed roll tells health alone (ACE <c>CreatureProfile</c>, CreatureProfile.cs:47-55 @95ef426d), so the mana loop passed over every creature of a kind until one of it was read (75 fights of 97), and the stamina floor
/// scored the drain with its cap taken as binding (69 times). What these prove: an unread Tusker Slave stands at its kind's maximum in the bestiary (600, as ACE builds weenie 1628), and the mana loop drains it; the policy's facts
/// carry it as the fullest source; the stamina floor scores the drain on that number and names it; a target her drains have emptied by the count is passed over by name and Revitalize Self stands. Each fails on the code before.
/// </summary>
public sealed class FightTargetStaminaTests
{
    /// <summary>ACE's answer to a failed Assess roll: the creature profile with its health alone (<c>CreatureProfile(creature, false)</c>, CreatureProfile.cs:47-55).</summary>
    private static void RollFails(FightManaTests.Rig r, uint guid) =>
        r.R.Server((p, s) => AceVendorWriters.IdentifyResponse(p, s, guid, new AceAppraisal { Success = false, Creature = new AceCreatureProfile(100, 100) }));

    private static FightManaTests.Rig Climber(uint mana, uint stamina, bool policy)
    {
        var r = new FightManaTests.Rig(mana: mana, stamina: stamina, knowsStaminaDrain: true) { Fight = new FightOptions { Kills = 1, MaxLevel = 1, StaminaFullPercent = 0, Seconds = 3600, ManaPolicy = policy }, HitsToKill = 6 };
        r.R.H.State.Self.Name = MageTemplate.ClimberName;
        r.R.H.State.Policy = Policies.Climber();
        r.R.H.State.Self.Qualities.Skills.Remove(MageTemplate.ManaConversion); // the climber has none: the bases are the costs
        r.R.Tick();
        r.Caster.ManaRegenPerSecond = 0;
        r.Caster.StaminaRegenPerSecond = 0;
        return r;
    }

    [Fact]
    public void An_unread_Tusker_Slave_stands_at_its_kinds_bestiary_maximum_and_the_mana_loop_drains_it()
    {
        // The by-the-sum loop (FightManaLoopBySumTests' rig): at stamina 10 the stamina line decides; the Slave's roll failed, and no Slave was read this fight.
        var r = Climber(mana: 300, stamina: 10, policy: false);
        var tusker = r.AddTusker(y: 28);
        RollFails(r, tusker);
        var scenario = r.Scenario();
        r.Run(scenario, 60, 0.25, () => r.Log.Lines.Any(l => l.Contains("mana loop: drain landed", StringComparison.Ordinal)));

        Assert.DoesNotContain(r.Log.Lines, l => l.Contains("TODO(m6-target-stamina-unread)", StringComparison.Ordinal));
        Assert.Contains(r.Log.Lines, l => l.Contains($"stamina read: Tusker Slave 0x{tusker:X8} (weenie 1628): its appraisal told no stamina", StringComparison.Ordinal) && l.Contains("assumed 600: its kind's full stamina 600, the bestiary's maximum", StringComparison.Ordinal));
        Assert.Contains(r.Log.Lines, l => l.Contains("mana loop: drain by the stamina line: Drain Stamina Other I on Tusker Slave", StringComparison.Ordinal) && l.Contains("it holds 600 stamina, gives 60", StringComparison.Ordinal)); // level I at 600: 10% is 60, doubled by its loss of -1, cut at its cap of 60
        Assert.Equal(1, scenario.ManaLoopDrains);
    }

    [Fact]
    public void The_policys_facts_carry_an_unread_Tusker_Slave_as_the_fullest_stamina_source()
    {
        // Her own path (vitals_policy on): the policy's line prints the fullest sources it was handed; before the fix an unread Slave was "stamina 0".
        var r = Climber(mana: 300, stamina: 100, policy: true);
        var tusker = r.AddTusker(y: 28);
        RollFails(r, tusker);
        var scenario = r.Scenario();
        static bool Fullest600(string l) => l.Contains("vitals policy: ", StringComparison.Ordinal) && l.Contains("fullest health", StringComparison.Ordinal) && l[l.IndexOf("fullest health", StringComparison.Ordinal)..].Contains(" stamina 600", StringComparison.Ordinal);
        r.Run(scenario, 60, 0.25, () => r.Log.Lines.Any(Fullest600));

        Assert.True(r.Log.Lines.Any(Fullest600), string.Join(Environment.NewLine, r.Log.Lines.Where(l => l.Contains("vitals policy: ", StringComparison.Ordinal) || l.Contains("stamina read", StringComparison.Ordinal)).Take(6)));
    }

    [Fact]
    public void The_stamina_floor_scores_the_drain_on_the_targets_read_stamina_and_names_where_it_came_from()
    {
        // FightAccountFormulaTests' rig: stamina 20 under the floor, cap IV, the Slave never appraised. Before the fix the floor logged TODO(f10-target-stamina) and took the cap as binding (100 / 0.25 = 400 stamina).
        var r = new FightManaTests.Rig(mana: 400, stamina: 20, knowsStaminaDrain: true) { Fight = new FightOptions { Kills = 1, MaxLevel = 4 } };
        r.Caster.ManaRegenPerSecond = 0;
        r.Caster.StaminaRegenPerSecond = 0;
        r.AddTusker();
        var scenario = r.Scenario();
        r.Run(scenario, 60, 0.25, () => r.Log.Lines.Any(l => l.Contains("pick: Drain Stamina Other IV on", StringComparison.Ordinal)));

        Assert.DoesNotContain(r.Log.Lines, l => l.Contains("f10-target-stamina", StringComparison.Ordinal));
        Assert.Contains(r.Log.Lines, l => l.Contains("pick: Drain Stamina Other IV on Tusker Slave", StringComparison.Ordinal) && l.Contains("it holds 600 (its kind's maximum in the bestiary, less her drains)", StringComparison.Ordinal));
    }

    [Fact]
    public void A_target_her_drains_emptied_by_the_count_is_passed_over_by_name_and_Revitalize_Self_stands()
    {
        // Her drains took 600 from the Slave (the count, SourceLoss with no loss): its kind's 600 less 600 is 0. Before the fix the floor took the cap as binding and cast the drain at it.
        var r = new FightManaTests.Rig(mana: 400, stamina: 20, knowsStaminaDrain: true) { Fight = new FightOptions { Kills = 1, MaxLevel = 4 } };
        r.Caster.ManaRegenPerSecond = 0;
        r.Caster.StaminaRegenPerSecond = 0;
        var tusker = r.AddTusker();
        var scenario = r.Scenario();
        scenario.NoteStaminaDrainYield(tusker, before: 0, expected: 600, after: 600); // a share of 1: not set aside by the yield rule
        r.Run(scenario, 30, 0.25, () => r.RevitalizeAnswers.Any());

        Assert.Contains(r.Log.Lines, l => l.Contains($"pick: Drain Stamina Other passes over Tusker Slave 0x{tusker:X8}: it holds no stamina by its read (its kind's maximum in the bestiary, less her drains); Revitalize Self", StringComparison.Ordinal));
        Assert.DoesNotContain(r.Caster.Answered, a => ScriptedCaster.StaminaDrainLine.Spells.Any(s => s.Id == a.Spell));
        Assert.NotEmpty(r.RevitalizeAnswers);
    }

    [Fact]
    public void A_landed_drain_counts_what_it_took_from_its_source_not_her_gain()
    {
        // Drain Stamina Other VI's loss of 0.25: a gain of 112 took 149 (ACE's 150 and its rounding); before the fix the count was 112.
        var r = new FightManaTests.Rig(mana: 400, stamina: 100, knowsStaminaDrain: true);
        var scenario = r.Scenario();
        scenario.NoteStaminaDrainYield(0x80001001, before: 100, expected: 112, after: 212, lossPercent: 0.25);

        Assert.Contains(r.Log.Lines, l => l.Contains("0x80001001 gave 112 stamina of the 112 expected (100 %); it took 149 from the target", StringComparison.Ordinal) && l.Contains("149 this fight", StringComparison.Ordinal));
        Assert.Contains(r.Log.Lines, l => l.Contains("TODO(m6-stamina-boost-mod)", StringComparison.Ordinal));
    }
}

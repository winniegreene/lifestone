using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Lifestone.Tests.Shared.Net;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// M6 sprint (<c>m6-press-before-retreat</c>, <c>m6-stance-every-cast</c>; <c>docs/session.md</c> section 152), over the scripted caster.
/// <para><b>Run 8's retreat replayed</b> (<c>cache/m6/sprint/run8/step3-levelup.log</c>, 2026-11-20 19:06:30 to 19:11:26 UTC, the Tusker Quarters, a stream of Tusker Slaves): from 19:06:37 the policy read "no fill is due" or "the next
/// bolt likely kills" at every decision while her mana fell from 336 to 135 with her stamina at 96 to 100%, as D88 has it (the mana runs down, the stamina stays full). Its decisive points, each set here as the log read it:</para>
/// <list type="bullet">
/// <item>19:11:12.362: mana 135 of 367, stamina 338 of 348, the bolt (Flame Bolt VI, up to 30): 105 after it, over the line. Here the policy presses instead: her stamina is over the press's ready line, the top less
/// Revitalize Self III's top roll (<c>docs/session.md</c> section 119, "The ready line");</item>
/// <item>19:11:21.194: mana 125, stamina 335: 95 after it, and the press as at 19:11:12;</item>
/// <item>19:11:26.046: mana 86, stamina 336, a new Tusker Slave swinging: the bolt would leave 56, under the line=84 (Lifestone Recall 74 + Drain Health Other I 10); the old gate admitted no press (her cheapest level, Stamina to
/// Mana Self II, needs 20 + 74 = 94) and she left: 153 s home and back, and a 56 s re-entry.</item>
/// </list>
/// <para>The rig's numbers that differ from hers, named: her maximum is the scripted mage's (mana 426, stamina 275), so the stamina is set at her share of her bar (336 of 348 is 96.6%: 266 of 275); the bolt is the rig's Flame Bolt III
/// at 30 base, as her Flame Bolt VI read "up to 30"; the plan cap of III also caps the dance at Stamina to Mana Self II and III (bases 20 and 30), and the book holds no I, as hers holds none (her book: II to VI,
/// <c>tools\fight-sim.ps1 cast "Stamina to Mana Self I" --her Qwinnie</c>). The line is run 8's own: <see cref="ManaWayOut.LineOf"/>(74, 10).</para>
/// </summary>
public sealed class FightPressBeforeRetreatTests(ITestOutputHelper output)
{
    private static readonly WayOutLine Run8Line = ManaWayOut.LineOf(74, 10);

    private static readonly uint[] HerDance = [.. VitalsMeans.StaminaToManaSelf.Skip(1).Take(5)]; // Stamina to Mana Self II to VI: no I

    private const string Slave = "Tusker Slave";

    private void Dump(FightManaTests.Rig r)
    {
        foreach (var line in r.Log.Lines.Where(l => l.Contains("way out", StringComparison.Ordinal) || l.Contains("mana: the dance", StringComparison.Ordinal) || l.Contains("stance", StringComparison.Ordinal) || l.Contains("buff refresh", StringComparison.Ordinal)).TakeLast(60))
        {
            output.WriteLine(line);
        }
    }

    /// <summary>Her share of her stamina bar on the rig's bar: run 8's <paramref name="stamina"/> of 348.</summary>
    private static uint Share(FightManaTests.Rig r, uint stamina)
    {
        r.R.H.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxStamina, out _, out var max);
        return (uint)Math.Round(stamina / 348.0 * max);
    }

    private static void Hit(FightManaTests.Rig r, FightScenario scenario, uint damage = 2, double thenSeconds = 0.3)
    {
        r.R.Server((p, s) => AceM3Writers.DefenderNotification(p, s, Slave, 4, 0.1, damage, 4, false, 0));
        r.Run(scenario, thenSeconds, 0.1);
    }

    /// <summary>The fight under way at a Tusker Slave on her, the way out armed with run 8's line, nothing coming back by itself.</summary>
    private static (FightManaTests.Rig Rig, FightScenario Scenario) Quarters()
    {
        var r = new FightManaTests.Rig(mana: 400, stamina: 275, knowsDrain: true, knowsDance: false, alsoKnown: HerDance) { HitsToKill = 400, Fight = new FightOptions { Kills = 200, MaxLevel = 3, Seconds = 3600 } };
        r.R.H.State.Self.Name = MageTemplate.ClimberName; // the climber: her fills go by the vitals policy, as Qwinnie's did
        r.Caster.ManaRegenPerSecond = 0;
        r.Caster.StaminaRegenPerSecond = 0;
        r.AddTusker(FightManaTests.PlayerY + 10);
        var scenario = r.Scenario();
        r.Run(scenario, 20, 0.1, () => r.BoltAnswers.Any()); // the fight under way
        Assert.Contains(r.Log.Lines, l => l.Contains("the fight begins: Flame Bolt III", StringComparison.Ordinal) && l.Contains("2 Stamina to Mana Self level(s) to dance", StringComparison.Ordinal));
        Hit(r, scenario);
        scenario.ArmWayOut(Run8Line);
        return (r, scenario);
    }

    /// <summary>The way out's pure decision (<see cref="ManaWayOut.Decide"/>) on the fight's own reads, as the armed line would ask it.</summary>
    private static WayOutAnswer Decide(FightManaTests.Rig r, FightScenario scenario)
    {
        var input = new WayOutInput(true, r.Mana, Run8Line, scenario.AttackerOn(r.View, r.Now), scenario.WayOutKillPending(r.View, r.Now), scenario.WayOutPress(r.View, r.Now), scenario.WayOutRefused, scenario.WayOutPotion(r.View));
        return ManaWayOut.Decide(in input);
    }

    /// <summary>Sets the bars as the log read them (after the last cast is answered), then runs to the next cast answered; its spell.</summary>
    private static uint NextCastAt(FightManaTests.Rig r, FightScenario scenario, uint mana, uint stamina)
    {
        r.Caster.SetVitals(mana, Share(r, stamina));
        var from = r.Caster.Answered.Count;
        for (var i = 0; i < 60 && r.Caster.Answered.Count == from; i++)
        {
            Hit(r, scenario, 2, 0.3); // the stream: a Slave on her throughout
        }

        Assert.True(r.Caster.Answered.Count > from, "a cast was answered");
        return r.Caster.Answered[from].Spell;
    }

    [Fact]
    public void Run_8_19_11_replayed_at_mana_86_and_stamina_near_full_she_presses_and_the_fight_goes_on()
    {
        var (r, scenario) = Quarters();

        // 19:11:12 and 19:11:21: her stamina is over the ready line, the top less Revitalize Self III's top roll, so the mana short over a kill is pressed for (docs/session.md section 119, "The ready line").
        var first = NextCastAt(r, scenario, 135, 338);
        Assert.True(VitalsMeans.StaminaToManaSelf.Contains(first), $"the press, not {r.Caster.Table[first].Name}");
        var second = NextCastAt(r, scenario, 125, 335);
        Assert.True(VitalsMeans.StaminaToManaSelf.Contains(second), $"the press, not {r.Caster.Table[second].Name}");
        Assert.False(Decide(r, scenario).Yes);

        // The press at 125 leaves her stamina at 133 of 275, under the ready line: the policy's Revitalize Self for the press after it goes next. The bars are set after it is answered, as at each point.
        var answered = r.Caster.Answered.Count;
        for (var i = 0; i < 60 && r.Caster.Answered.Count == answered; i++)
        {
            Hit(r, scenario, 2, 0.3);
        }

        Assert.True(r.Caster.Answered.Count > answered, "a cast was answered after the press");
        Assert.True(VitalsMeans.RevitalizeSelf.Contains(r.Caster.Answered[answered].Spell), $"Revitalize Self, not {r.Caster.Table[r.Caster.Answered[answered].Spell].Name}");

        // 19:11:26: mana 86, stamina 336 of 348, a Slave swinging.
        r.Caster.SetVitals(86, Share(r, 336));
        r.R.Tick();
        Assert.True(scenario.AttackerOn(r.View, r.Now));
        Assert.True(scenario.WayOutPress(r.View, r.Now), "a press that leaves the recall paid is to be had"); // the old gate: no level, base + 74 is 94 or more
        Assert.False(Decide(r, scenario).Yes, "she does not leave"); // over the line and nothing refused yet: the rule waits for the fight's gate

        var from = r.Caster.Answered.Count;
        var bolts = r.BoltAnswers.Count();
        for (var i = 0; i < 60 && r.BoltAnswers.Count() == bolts; i++)
        {
            Hit(r, scenario, 2, 0.3);
            Assert.False(Decide(r, scenario).Yes, $"no retreat at mana {r.Mana}");
        }

        Dump(r);
        Assert.Contains(r.Caster.Answered[from].Spell, VitalsMeans.StaminaToManaSelf); // the press first
        Assert.True(r.BoltAnswers.Count() > bolts, "the bolts go on after the press");
        Assert.False(scenario.WayOutRefused);
        Assert.Contains(r.Log.Lines, l => l.Contains("way out: a press before the line: mana 86 of ", StringComparison.Ordinal) && l.Contains("line=84 (Lifestone Recall 74 + Drain Health Other I 10)", StringComparison.Ordinal) && l.Contains("a fizzle leaves 81", StringComparison.Ordinal) && l.Contains("2 fizzle(s) are paid before the recall's 74 (m6-press-before-retreat)", StringComparison.Ordinal));
        Assert.Contains(r.Log.Lines, l => l.Contains("way out: check after the press: it landed; mana 86 -> ", StringComparison.Ordinal) && l.Contains("over the line and one bolt", StringComparison.Ordinal));
        Assert.DoesNotContain(r.Log.Lines, l => l.Contains("she leaves (bolt-refused)", StringComparison.Ordinal));
    }

    [Fact]
    public void A_run_of_fizzles_ends_the_press_while_the_recall_is_still_paid_and_then_she_leaves()
    {
        var (r, scenario) = Quarters();
        r.Caster.SetVitals(86, Share(r, 336));
        r.R.Tick();
        r.Caster.FizzleNext(s => VitalsMeans.StaminaToManaSelf.Contains(s.Id), 10); // far more than the recall pays

        for (var i = 0; i < 80 && !scenario.WayOutRefused; i++)
        {
            Hit(r, scenario, 1, 0.3);
            Assert.True(r.Mana >= Run8Line.RecallCost, $"the recall stays paid: mana {r.Mana}");
        }

        Dump(r);
        Assert.Equal(2, r.Caster.Answered.Count(a => a.Fizzled && VitalsMeans.StaminaToManaSelf.Contains(a.Spell))); // 86 -> 81 -> 76; a third would leave 71
        Assert.Equal(76u, r.Mana);
        Assert.True(scenario.WayOutRefused, "with no press left to try, the fight asks to leave");
        Assert.True(Decide(r, scenario).Yes, "she leaves with the recall paid");
        Assert.Contains(r.Log.Lines, l => l.Contains("way out: check after the press: it did not land; mana 86 -> 76", StringComparison.Ordinal));
        Assert.Contains(r.Log.Lines, l => l.Contains("ManaDance(", StringComparison.Ordinal) && l.Contains("+fizzles(1)", StringComparison.Ordinal));
    }

    [Fact]
    public void A_press_refused_for_the_stance_asks_the_stance_and_is_pressed_after_it_not_set_aside()
    {
        // m6-stance-every-cast: a read or a peace order left her out of the magic stance as the way out's press began. The stance guard refuses the press before it is sent; the dance used to read that as a press that did
        // not land and set itself aside 30 s, and with no press the way out left.
        var (r, scenario) = Quarters();
        r.Caster.SetVitals(86, Share(r, 336));
        r.R.CombatModeIs(1); // ACE's NonCombat
        r.R.Tick();
        var modes = r.Caster.ModesSent.Count;

        for (var i = 0; i < 60 && !r.Caster.Answered.Any(a => !a.Fizzled && VitalsMeans.StaminaToManaSelf.Contains(a.Spell)); i++)
        {
            Hit(r, scenario, 1, 0.3);
            Assert.False(Decide(r, scenario).Yes, $"no retreat at mana {r.Mana}");
        }

        Dump(r);
        Assert.Contains(8, r.Caster.ModesSent.Skip(modes)); // the magic stance asked again
        Assert.Contains(r.Caster.Answered, a => !a.Fizzled && VitalsMeans.StaminaToManaSelf.Contains(a.Spell)); // and the press went after it
        Assert.True(scenario.StanceRefusals >= 1);
        Assert.Contains(r.Log.Lines, l => l.Contains("the dance's Stamina to Mana Self was refused for the stance; no refusal is counted for it", StringComparison.Ordinal));
        Assert.DoesNotContain(r.Log.Lines, l => l.Contains("the dance is set aside", StringComparison.Ordinal));
        Assert.DoesNotContain(r.Log.Lines, l => l.Contains("she leaves (bolt-refused)", StringComparison.Ordinal));
    }
}

using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Lifestone.Tests.Shared.Net;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The fight's half of the way out, over the scripted caster: the retreat's drink for the recall, the idle watch, and a bolt that goes with the mana over it. No mana reserve (docs/autopilot-rules.md, "The way out has no mana reserve").
/// </summary>
public sealed partial class FightScenarioTests
{
    private static uint[] DrainIds => [.. ScriptedCaster.DrainLine.Spells.Select(s => s.Id)];

    /// <summary>
    /// The fight under way, an attacker on her at full health (the bolts modelled against it are put right: the rig's bolt is a level VII at 70 mana, so the rule's bolt is refused under 130), the mana and the stamina as the case wants them and nothing
    /// coming back by itself.
    /// </summary>
    private static (FightManaTests.Rig Rig, FightScenario Scenario, List<uint> Spells, uint[] Tuskers) AtTheLine(uint mana, uint stamina, bool knowsDance = false, uint manaPotions = 0, bool attackable = false)
    {
        var (r, scenario, spells, t) = Engaged(knowsDance: knowsDance, manaPotions: manaPotions, attackable: attackable);
        r.Caster.ManaRegenPerSecond = 0;
        r.Caster.StaminaRegenPerSecond = 0;
        r.Run(scenario, 3, 0.1); // the opening bolt is out of the way
        Hit(r, scenario, 3);
        TuskerHealth(r, t[0], 1f);
        r.Caster.SetVitals(mana, stamina);
        return (r, scenario, spells, t);
    }

    [Fact]
    public void With_the_mana_over_the_bolt_the_bolt_goes_with_an_attacker_on_her()
    {
        var (r, scenario, spells, _) = AtTheLine(mana: 129, stamina: 275);
        var from = spells.Count;

        Assert.True(FightManaTests.Rig.IsBolt(FirstAfter(r, scenario, spells, from)));
    }

    [Fact]
    public void A_retreat_whose_recall_is_not_paid_for_waits_while_the_potions_pay_it_M6_8()
    {
        // The sixth death: the retreat was taken at mana 1 with 104 potions held; the way home's need failed and she was killed standing. The rig's recall costs 50; the autopilot arms what it needs (no mana reserve, the potion rule).
        var (r, scenario, spells, _) = AtTheLine(mana: 5, stamina: 0, manaPotions: 10);
        scenario.ArmRecall(50);
        var drunkBefore = r.Caster.PotionsDrunk;

        Assert.True(scenario.DrinkForRecall(r.View)); // the autopilot asks before it stops the fight for the retreat
        var from = spells.Count;
        for (var i = 0; i < 70 && scenario.DrinkForRecall(r.View); i++)
        {
            Hit(r, scenario, 1);
        }

        Assert.False(scenario.DrinkForRecall(r.View)); // paid: the retreat is taken now
        Assert.True(r.Mana >= 50, $"mana {r.Mana}");
        Assert.InRange(r.Caster.PotionsDrunk - drunkBefore, 2, 3); // 5 to 50 at 25 a potion, and nothing else spent it
        Assert.DoesNotContain(spells.Skip(from), FightManaTests.Rig.IsBolt); // no bolt came before the recall was paid
        Assert.Contains(r.Log.Lines, l => l.Contains("way out: the retreat waits for the recall's mana: mana 5 of ", StringComparison.Ordinal) && l.Contains("(" + ManaWayOut.RecallTag + ")", StringComparison.Ordinal));
        Assert.Contains(r.Log.Lines, l => l.Contains("way out: the reserve: mana 5 of ", StringComparison.Ordinal) && l.Contains("the recall, before the retreat", StringComparison.Ordinal));

        var (bare, none, _, _) = AtTheLine(mana: 5, stamina: 0);
        none.ArmRecall(50);
        Assert.False(none.DrinkForRecall(bare.View)); // no potion held: the retreat is taken as before
    }

    [Fact]
    public void With_an_attacker_on_her_and_nothing_started_for_two_seconds_the_fight_says_what_it_waits_for_M6_8()
    {
        // Live 2026-11-11 19:37:34 UTC: eight seconds with a tusker on her and not one line of the log. No mana, no potion, no stamina: the mana order waits, which is the stillness the line names.
        var (r, scenario, _, _) = AtTheLine(mana: 0, stamina: 0, attackable: true);
        for (var i = 0; i < 12; i++)
        {
            Hit(r, scenario, 1, 0.5); // six seconds of attacks, nothing she can do
        }

        Assert.True(scenario.IdleLines >= 1, $"idle lines {scenario.IdleLines}");
        var said = r.Log.Lines.First(l => l.Contains("(m6-fight-idle)", StringComparison.Ordinal));
        Assert.Contains("idle: an attacker is on her and nothing has started for ", said, StringComparison.Ordinal);
        Assert.Contains(" phase=Mana mana_phase=Waiting ", said, StringComparison.Ordinal);
        Assert.Contains(" mana 0/", said, StringComparison.Ordinal);
    }

}

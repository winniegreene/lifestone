using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// M6 drain fits (docs/session.md section 126): the fight picker takes a health drain as its attack only when its whole give fits the health she is missing. The life-through rule (section 113, the owner's rule of 2026-11-16 for a
/// creature she cannot reach) is not the picker's and keeps its own: here, over the scripted ACE in the Tusker Cave (<see cref="CaveRig"/>), a Crimsonback behind the torch at full health, she missing 30 of her health, and Drain Health Other I's
/// whole give (56) over it, she still drains it through the obstacle.
/// </summary>
public sealed partial class FightScenarioTests
{
    [Fact]
    public void M6_drain_fits_an_attacker_no_bolt_reaches_still_gets_its_life_through_drain_whose_whole_give_is_over_her_missing_health()
    {
        var r = CaveRig(DrainOneToFour, Unending());
        AddCrimsonback(r);
        var walk = TorchWalk();
        var scenario = ToTheFight(r, r.Scenario(walk));
        var max = HealthMaxOf(r);
        r.SetHealth(max - 30);

        // Drain Health Other I at the full Crimsonback (110): ACE takes round(110 x 0.25) = 28 and gives round(28 x 2) = 56 (its loss is -1), over the 30 she is missing.
        BuffStatMods.Transfer(DrainPicker.RowOf(DrainOne)!.Value, 110, uint.MaxValue, out _, out var whole);
        Assert.Equal(56u, whole);

        for (var i = 0; i < 120 && r.CastSpells.Count == 0; i++)
        {
            if (i % 8 == 0)
            {
                SpellHit(r);
            }

            r.Frame(scenario);
        }

        Assert.Equal([DrainOne], r.CastSpells); // the life-through's drain, not a wait: ACE gives her the 30 she is missing and takes 15 of its 28
        Assert.Equal(CrimsonGuid, r.CastTargets[0]);
        Assert.Equal(1, LinesWith(r, LifeAt + "2.5 m off, cannot be reached by the bolt (no clear line from here): Drain Health Other I (1237) at it through the obstacle: its modelled health 110 of 110 (assumed full); the drain is expected to take 14.9 and gives her 30 if it lands"));
        Assert.Equal(0, LinesWith(r, "health: drain as an attack"));
        Assert.Equal(0, walk.Legs);
    }
}

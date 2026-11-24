using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Scenarios;
using Source = Lifestone.Client.Session.Scenarios.FightScenario.TargetStaminaSource;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// M6 14 (live 2026-11-14: out of stamina at 16 of 272 and not draining): with Assess Creature untrained, most appraisals of a level 80 Tusker Slave fail their roll against its Deception and tell no stamina, and every
/// unread Slave was passed over though the ones read held 600. What this proves: a creature's own reading wins; an unread creature of a kind read this fight stands at the kind's stamina less what her drains took from it,
/// never under 0. M6 sprint (docs/session.md section 190; sprint runs 9-11: 75 fights of 97 passed an unread kind over until one of it was read): a kind no appraisal read yet stands at the bestiary's maximum, and only a
/// kind nothing tells is passed over (null).
/// </summary>
public sealed class StaminaForPickTests
{
    [Theory]
    [InlineData(570u, 600u, 120u, 570u)] // its own reading wins over its kind's
    [InlineData(null, 600u, 0u, 600u)] // unread, its kind read at 600 (the live Slaves): assumed full
    [InlineData(null, 600u, 118u, 482u)] // unread, two of her drains took 118 from it: 600 less 118
    [InlineData(null, 600u, 700u, 0u)] // drained past the kind's reading: 0, never under
    [InlineData(null, null, 0u, null)] // no creature of its kind read and no bestiary maximum: passed over
    public void An_unread_creature_stands_at_its_kinds_read_stamina_less_her_drains_and_its_own_reading_wins(uint? read, uint? kindRead, uint drained, uint? expected)
    {
        Assert.Equal(expected, FightScenario.StaminaForPick(read, kindRead, null, drained, out _));
    }

    [Theory]
    [InlineData(null, null, 600, 0u, 600u, nameof(Source.Bestiary))] // no appraisal of its kind told yet (runs 9-11's passed-over case): the bestiary's maximum
    [InlineData(null, null, 600, 150u, 450u, nameof(Source.Bestiary))] // one Drain Stamina Other VI took 150 from it (SourceLoss)
    [InlineData(null, 450u, 600, 0u, 600u, nameof(Source.Bestiary))] // the only reading of its kind was a drained creature's: not the kind's full stamina
    [InlineData(null, 700u, 600, 100u, 600u, nameof(Source.KindRead))] // an appraisal told more than the table: an enchanted one; less 100
    [InlineData(null, 600u, 600, 0u, 600u, nameof(Source.KindRead))] // the live case: the reading and the table agree, the reading named
    [InlineData(570u, null, 600, 30u, 570u, nameof(Source.Appraisal))] // its own reading wins
    [InlineData(null, null, 0, 0u, null, nameof(Source.None))] // a table row of 0 is no maximum
    public void A_kind_no_appraisal_has_read_stands_at_the_bestiarys_maximum_less_her_drains(uint? read, uint? kindRead, int tableMax, uint drained, uint? expected, string source)
    {
        Assert.Equal(expected, FightScenario.StaminaForPick(read, kindRead, tableMax, drained, out var from));
        Assert.Equal(source, from.ToString());
    }

    [Fact]
    public void The_bestiarys_Tusker_Slave_holds_the_stamina_the_server_builds_it_with_and_her_appraisals_read()
    {
        // ACE builds weenie 1628 with stamina 600 (tools\fight-sim.ps1 creature 1628, 2026-11-22: "health 400  stamina 600  mana 60"); the world database holds its MaxStamina row at init 300 with 0 ranks and Endurance at
        // 300 (read-only SELECTs, 2026-11-22); sprint run 9's successful appraisals told 600 ("it held 600", 2026-11-20T20:17:06Z). The fight's fallback reads this.
        Assert.Equal(600, Bestiary.Find(1628)?.Vitals.MaxStamina);
        Assert.Equal(600u, FightScenario.KindFullStamina(null, Bestiary.Find(1628)?.Vitals.MaxStamina, out var source));
        Assert.Equal(Source.Bestiary, source);
    }

    [Theory]
    [InlineData(112u, 0.25, 149u)] // Drain Stamina Other VI on a Slave at 600: ACE takes 150 and gives round(150 x 0.75) = 112; the inverse reads 149 (the rounding)
    [InlineData(60u, -1.0, 30u)] // level I (loss -1): ACE takes 30 and gives 60 (the gain doubled, cut at the cap)
    [InlineData(100u, 0.0, 100u)] // no loss: what she gained is what it lost
    [InlineData(0u, 1.0, 0u)] // a loss of 1 gives nothing: what the gain says
    public void What_a_drain_took_from_its_source_is_her_gain_over_one_less_the_loss(uint gain, double lossPercent, uint taken)
    {
        Assert.Equal(taken, FightScenario.SourceLoss(gain, lossPercent));
    }
}

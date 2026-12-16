using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Tests.Session.Vitals;

/// <summary><see cref="ManaWayOut"/>: the rule by level, the recall's mana, the pound's bound and the recall's need. No mana reserve (docs/autopilot-rules.md, "The way out has no mana reserve").</summary>
public sealed class ManaWayOutTests
{
    /// <summary>
    /// The recall's mana (Lifestone Recall's base mana 50, the live log of 2026-11-24 20:47:46 UTC; a Mana Potion gives 25: SELECT value FROM weenie_properties_int WHERE object_Id = 379 AND type = 90): paid, it is cast;
    /// short under the potion rule, a drink first, and with none held the old order; under the pound rule it is cast whatever the mana.
    /// </summary>
    [Fact]
    public void Short_of_the_recall_the_potion_rule_drinks_and_the_pound_rule_casts()
    {
        Assert.Equal(RecallMana.Cast, ManaWayOut.ForRecall(RecallRule.Potion, 50, 50, drinkHeld: false));
        Assert.Equal(RecallMana.Drink, ManaWayOut.ForRecall(RecallRule.Potion, 30, 50, drinkHeld: true));
        Assert.Equal(RecallMana.Short, ManaWayOut.ForRecall(RecallRule.Potion, 30, 50, drinkHeld: false));
        Assert.Equal(RecallMana.Cast, ManaWayOut.ForRecall(RecallRule.Pound, 30, 50, drinkHeld: false));
    }

    /// <summary>
    /// The recall station starts at its share of the mana (<see cref="ManaWayOut.RecallNeed"/>) under both rules, so before the station a held drink pays for it; none held is short. 16:43:10 of the m6r7 run:
    /// level 52 with Mana Conversion trained (the pound rule), mana 16, 9 Mana Potions held, and the station's "need mana does not hold" (72 of 359).
    /// </summary>
    [Fact]
    public void Short_of_the_recall_stations_share_she_pays_first_under_either_rule()
    {
        Assert.Equal(RecallMana.Cast, ManaWayOut.ForStart(72, 72, drinkHeld: false));
        Assert.Equal(RecallMana.Drink, ManaWayOut.ForStart(16, 72, drinkHeld: true));
        Assert.Equal(RecallMana.Short, ManaWayOut.ForStart(16, 72, drinkHeld: false));
    }

    /// <summary>The pound's bound: the fizzles her mana pays at ACE's 5 a fizzle (Player.CalculateManaUsage, Player_Magic.cs 566-583 @95ef426d), at least one try; the potion rule keeps the recall's five fizzles.</summary>
    [Fact]
    public void The_pound_is_bounded_by_the_fizzles_her_mana_pays()
    {
        Assert.Equal(1, ManaWayOut.PoundTries(0));
        Assert.Equal(1, ManaWayOut.PoundTries(9));
        Assert.Equal(10, ManaWayOut.PoundTries(50));
        var pound = ManaWayOut.RecallCastRules(RecallRule.Pound, 50);
        Assert.Equal((10, 10), (pound.MaxFizzles, pound.MaxManaTries));
        var potion = ManaWayOut.RecallCastRules(RecallRule.Potion, 50);
        Assert.Equal((Lifestone.Client.Session.Fighter.RecallHome.MaxFizzles, 0), (potion.MaxFizzles, potion.MaxManaTries));
    }

    /// <summary>The busy refusals a recall's cast absorbs: none for the recall station and the retreat, which retry a busy refusal themselves; a script leg asks for the casts' own default, and the cap on fizzles is the same.</summary>
    [Fact]
    public void The_recalls_busy_retries_are_the_askers_and_its_fizzle_cap_is_the_rules()
    {
        Assert.All([RecallRule.Pound, RecallRule.Potion], rule =>
        {
            var station = ManaWayOut.RecallCastRules(rule, 50);
            var script = ManaWayOut.RecallCastRules(rule, 50, Lifestone.Client.Session.Casting.CastRules.DefaultBusyRetries);
            Assert.Equal(0, station.MaxBusy);
            Assert.Equal(Lifestone.Client.Session.Casting.CastRules.DefaultBusyRetries, script.MaxBusy);
            Assert.Equal((station.Name, station.MaxFizzles, station.MaxManaTries), (script.Name, script.MaxFizzles, script.MaxManaTries));
        });
    }

    /// <summary>What the recall needs: its base mana, or the recall station's 20% of her maximum when that is more.</summary>
    [Fact]
    public void The_recalls_need_is_its_cost_or_the_stations_share()
    {
        var recall = WorldActionRig.Spell(Lifestone.Client.Session.Fighter.RecallHome.LifestoneRecallSpell, DatReaderWriter.Enums.SpellType.Enchantment) with { Name = "Lifestone Recall", BaseMana = 50 };
        Assert.Equal(50u, ManaWayOut.RecallNeed(recall, 166)); // the live maximum: 20% is 33.2
        Assert.Equal(80u, ManaWayOut.RecallNeed(recall, 400));
    }

    /// <summary>The recall's need with no maximum read is the cast alone (the travel legs); the waits and the station share keep each caller's answer.</summary>
    [Theory]
    [InlineData(0u, 50u)]
    [InlineData(166u, 50u)]
    [InlineData(400u, 80u)]
    public void The_recalls_need_reads_the_maximum_only_when_it_is_given(uint manaMax, uint need)
    {
        var recall = WorldActionRig.Spell(Lifestone.Client.Session.Fighter.RecallHome.LifestoneRecallSpell, DatReaderWriter.Enums.SpellType.Enchantment) with { Name = "Lifestone Recall", BaseMana = 50 };
        Assert.Equal(need, ManaWayOut.RecallNeed(recall, manaMax));
        Assert.Equal((20d, 120d, 180d), (ManaWayOut.MinManaPercent, ManaWayOut.SpellManaSeconds, ManaWayOut.RecallManaSeconds));
    }

    /// <summary>Each condition of the recall's payment, in the order it is named.</summary>
    [Theory]
    [InlineData(false, false, null, null, true, 99u, 50u, false, "not in the book")]
    [InlineData(true, true, null, null, true, 99u, 50u, false, "refused for components this run")]
    [InlineData(true, false, false, null, true, 99u, 50u, false, "the lifestone tie is known false")]
    [InlineData(true, false, null, "Prismatic Taper", true, 99u, 50u, false, "the pack is short: Prismatic Taper")]
    [InlineData(true, false, null, null, false, 0u, 50u, false, "the mana is unread")]
    [InlineData(true, false, null, null, true, 49u, 50u, false, "mana 49 under 50")]
    [InlineData(true, false, true, null, true, 50u, 50u, true, "mana 50 of 50 needed, the components held")]
    public void The_recall_is_paid_or_named(bool known, bool unavailable, bool? tied, string? shortOf, bool manaRead, uint mana, uint cost, bool payable, string why) =>
        Assert.Equal((payable, why), ManaWayOut.RecallPayable(known, unavailable, tied, shortOf, manaRead, mana, cost));
}

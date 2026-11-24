using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// M6 sprint (<c>m6-loot-drinks-ditched</c>, <c>m6-loot-potions-unused</c>, docs/session.md section 191; the owner's rulings of 2026-11-22): the loot plan given the stamina dance's reading leaves every drink she uses
/// (<see cref="MageLootVerdict.Ditched"/>), whatever its value, and keeps a quest's want; given none, her drinks go by the value rules. A potion she does not drink (<see cref="MageLootVerdict.PotionUnused"/>) is left either way:
/// drinks are never looted to sell. Run 11's 17:04:40.809 plan kept <c>Health Elixir value 1000 burden 75 v/b 13.33</c>, its 16:18:07.888 plan a Mana Tincture of value 500 and burden 50, and its 16:53:21.876 plan
/// <c>Mana Elixir value 1000 burden 75 v/b 13.33</c> (<c>cache/m6/sprint/run11/step3-levelup.log</c>).
/// </summary>
public sealed class MageLootDrinksDitchedTests
{
    private const string Reading = "the stamina dance pays: a test's reading";
    private const uint Misc = MageLootRules.PotionItemType;
    private const uint HealthElixir = 2458;
    private const uint ManaElixir = 2461;
    private const uint StaminaBrew = 27324;

    private static MageLootItem[] Corpse() =>
    [
        new(1, "Mana Tincture", Misc, 500, 50, Wcid: ManaDrinks.TinctureWcid, Potion: true),
        new(2, "Health Elixir", Misc, 1000, 75, Wcid: HealthElixir, Potion: true),
        new(3, "Gold Platter", Misc, 900, 300, Wcid: 9312),
        new(4, "Pyreal", 0x40, 120, 0),
        new(5, "Mana Tincture", Misc, 500, 50, KeepAside: MageLootRules.QuestWantPrefix + ManaDrinks.TinctureWcid, Wcid: ManaDrinks.TinctureWcid, Potion: true), // a quest's want, whatever it is
        new(6, "Mana Elixir", Misc, 1000, 75, Wcid: ManaElixir, Potion: true),
        new(7, "Stamina Brew", Misc, 300, 100, Wcid: StaminaBrew, Potion: true), // value 300 and burden 100: weenie_properties_int types 19 and 5 (a read-only SELECT, 2026-11-22), as the others
        new(8, "Mana Elixir", Misc, 1000, 75, KeepAside: MageLootRules.QuestWantPrefix + ManaElixir, Wcid: ManaElixir, Potion: true), // a quest's want of a potion she does not drink
    ];

    [Fact]
    public void M6_sprint_a_potion_is_a_consumable_of_the_misc_type_by_its_description()
    {
        Assert.True(MageLootRules.IsPotion(0x80, MageLootRules.ConsumableFlag)); // the 52 consumables of ItemType 128 in the world database
        Assert.True(MageLootRules.IsPotion(0x80, MageLootRules.ConsumableFlag | 0x10)); // any other flag beside it
        Assert.False(MageLootRules.IsPotion(0x20, MageLootRules.ConsumableFlag)); // a consumable of ItemType Food: a Kumiss, a Mead or a food, not told apart on the wire
        Assert.False(MageLootRules.IsPotion(0x80, 0)); // a Misc item that is no consumable: a healing kit (WeenieType 28), an essence (WeenieType 70)
    }

    [Fact]
    public void M6_sprint_with_the_dance_reading_every_drink_she_uses_is_left_and_named_and_a_quests_want_is_kept()
    {
        var plan = new MageLootRules().Plan("Corpse of Tusker Guard", "Qwinnie", Corpse(), burden: 0, capacity: 20_000, freeSlots: 50, drinksDitched: Reading);

        Assert.Equal(MageLootVerdict.Ditched, plan.VerdictOf(1));
        Assert.Equal(MageLootVerdict.Ditched, plan.VerdictOf(2)); // a Health Elixir is a drink she uses (HealthDrinks.All)
        Assert.Equal(MageLootVerdict.Keep, plan.VerdictOf(3));
        Assert.Equal(MageLootVerdict.Pyreals, plan.VerdictOf(4));
        Assert.Equal(MageLootVerdict.KeepAside, plan.VerdictOf(5));
        Assert.Equal(MageLootVerdict.PotionUnused, plan.VerdictOf(6));
        Assert.Equal(MageLootVerdict.PotionUnused, plan.VerdictOf(7));
        Assert.Equal(MageLootVerdict.KeepAside, plan.VerdictOf(8));
        Assert.Equal([4u, 8u, 5u, 3u], plan.Kept); // the quest wants first, the higher value per burden of them first
        Assert.Equal(Reading, plan.DrinksDitchedWhy);
        Assert.Equal((2, 2), (plan.Count(MageLootVerdict.Ditched), plan.Count(MageLootVerdict.PotionUnused)));
        Assert.Contains(" drinks_ditched=2 potions_unused=2)", plan.Summary(), StringComparison.Ordinal);
        Assert.Contains("loot: left Health Elixir value 1000 burden 75 v/b 13.33 (floor 1, a drink she uses while the stamina dance covers her mana: no drink is kept, so none is picked up (m6-loot-drinks-ditched))", plan.DecisionLines());
        Assert.Contains("loot: left Stamina Brew value 300 burden 100 v/b 3 (floor 1, a potion she does not drink: no drink is looted to sell (m6-loot-potions-unused))", plan.DecisionLines());
    }

    [Fact]
    public void M6_sprint_with_no_reading_her_drinks_go_by_the_value_rules_and_a_potion_she_does_not_drink_is_still_left()
    {
        var plan = new MageLootRules().Plan("Corpse of Tusker Guard", "Qwinnie", Corpse(), burden: 0, capacity: 20_000, freeSlots: 50);

        Assert.Equal(MageLootVerdict.Keep, plan.VerdictOf(1));
        Assert.Equal(MageLootVerdict.Keep, plan.VerdictOf(2));
        Assert.Equal(MageLootVerdict.PotionUnused, plan.VerdictOf(6)); // run 11 kept this at 16:53:21.876, value 1000
        Assert.Equal(MageLootVerdict.PotionUnused, plan.VerdictOf(7));
        Assert.Equal(MageLootVerdict.KeepAside, plan.VerdictOf(8));
        Assert.Null(plan.DrinksDitchedWhy);
        Assert.Equal(0, plan.Count(MageLootVerdict.Ditched));
        Assert.DoesNotContain("drinks_ditched=", plan.Summary(), StringComparison.Ordinal);
        Assert.Contains(" potions_unused=2)", plan.Summary(), StringComparison.Ordinal);
    }
}

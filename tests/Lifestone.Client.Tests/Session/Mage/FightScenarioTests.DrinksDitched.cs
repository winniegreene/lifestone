using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Fighter;
using Lifestone.Client.Tests.Session.Journey;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// M6 sprint (<c>m6-loot-drinks-ditched</c>, docs/session.md section 191; the owner's ruling of 2026-11-22): while the stamina dance covers her mana, no drink she uses is picked up from a corpse. After each run's first
/// <c>potions: ditched</c> reading the loot made 20 pick-ups of them in run 6, 20 in run 9, 4 in run 11 and 4 in run 12 (<c>cache/m6/sprint/run{6,9,11,12}</c>, their <c>loot: took</c> lines); run 11's 16:18:07.888 plan kept
/// <c>Mana Tincture value 500 burden 50 v/b 10 (floor 1)</c> and merged it into her held stack of 8. The plan reads the rule's one read (<c>DrinkDitch.Now</c>) and leaves the drink; when the dance stops covering her, it is
/// looted again by its value. M6 sprint (<c>m6-loot-potions-unused</c>; the owner's ruling of 2026-11-22: drinks are never looted to sell): a potion she does not drink is left whatever the dance reads. Over the whole runs the loot
/// took such potions 16 times in run 6, 22 in run 9, 4 in run 11 and 7 in run 12: a Mana Elixir or Tonic 7, 14, 3 and 4 times, a Stamina Brew, Tonic, Elixir or Philtre 9, 8, 1 and 3 times (their <c>loot: took</c> lines).
/// </summary>
public sealed partial class FightScenarioTests
{
    private const uint TinctureOnCorpse = 0x8C0E0101;
    private const uint ElixirOnCorpse = 0x8C0E0102;
    private const uint DiamondOnCorpse = 0x8C0E0103;
    private const uint ManaElixir = 2461; // weenie type 18 (Food), ItemType 128, UseSound 65, weenie_properties_int type 89 = 6 and type 90 = 65 (read-only SELECTs, 2026-11-22): a potion no path of hers drinks (ManaDrinks.All)

    /// <summary>A rig whose one kill's corpse holds a Mana Tincture, a Mana Elixir and a Diamond, with the dance's shape on her (<see cref="DrinksDitchedShape"/>): Mana Conversion trained, or not.</summary>
    private static Rig DanceRig(bool manaConversion)
    {
        var r = new Rig(fight: LootRetryFight(kills: 1)) { Corpses = true };
        foreach (var (id, info) in DrinksDitchedShape.Table())
        {
            r.Table.TryAdd(id, info); // the fight's SpellTable holds the dance's rows, as the live one does
        }

        DrinksDitchedShape.Qualities(r.View.State, manaConversion);
        DrinksDitchedShape.Arrive(r.R, r.Table, 0x8C0D0201);
        r.Add(SlaveA, TuskerSlave, Den, 30);
        r.CorpseItems.Add((TinctureOnCorpse, ManaDrinks.TinctureWcid, 0x80, 500, 50, "Mana Tincture"));
        r.CorpseItems.Add((ElixirOnCorpse, ManaElixir, 0x80, 1000, 75, "Mana Elixir"));
        r.CorpseItems.Add((DiamondOnCorpse, 9313, 0x800, 5000, 10, "Diamond"));
        r.CorpseItemFlags[TinctureOnCorpse] = MageLootRules.ConsumableFlag; // ACE's Food object's flag (Food.cs 35 @95ef426d), as every potion's CreateObject carries it
        r.CorpseItemFlags[ElixirOnCorpse] = MageLootRules.ConsumableFlag;
        return r;
    }

    [Fact]
    public void M6_sprint_with_the_dance_covering_her_the_corpses_mana_tincture_is_left_and_the_check_after_says_so()
    {
        var r = DanceRig(manaConversion: true);
        Assert.True(StaminaDanceRead(r), "the rig's shape: the dance covers her");

        Assert.Equal(ScenarioStatus.Succeeded, r.Run(r.Scenario(new FakeWalk())));

        Assert.DoesNotContain(TinctureOnCorpse, r.Picked);
        Assert.Contains(DiamondOnCorpse, r.Picked);
        Assert.DoesNotContain(ElixirOnCorpse, r.Picked); // a potion she does not drink: never looted to sell (m6-loot-potions-unused)
        Assert.False(r.View.State.Self.Inventory.Find(TinctureOnCorpse).Held);
        Assert.Equal(1, LinesWith(r, "loot: drinks: check before: ditched: the stamina dance pays: "));
        Assert.Single(r.Log.Lines, l => l.Contains("loot: left Mana Tincture value 500 burden 50 v/b 10 ", StringComparison.Ordinal) && l.EndsWith(", a drink she uses while the stamina dance covers her mana: no drink is kept, so none is picked up (m6-loot-drinks-ditched))", StringComparison.Ordinal));
        Assert.Contains(r.Log.Lines, l => l.Contains(" drinks_ditched=1 potions_unused=1)", StringComparison.Ordinal));
        Assert.Equal(1, LinesWith(r, "loot: drinks: check after: 1 drink(s) left on 'Corpse of Tusker Slave' 0x80001101 ('Mana Tincture' 0x8C0E0101); the drinks she holds 0 -> 0 (m6-loot-drinks-ditched)"));
        Assert.Equal(0, LinesWith(r, "the rule was not honoured (m6-loot-drinks-ditched)"));
        Assert.Single(r.Log.Lines, l => l.Contains("loot: left Mana Elixir value 1000 burden 75 v/b 13.33 ", StringComparison.Ordinal) && l.EndsWith(", a potion she does not drink: no drink is looted to sell (m6-loot-potions-unused))", StringComparison.Ordinal));
        Assert.Equal(1, LinesWith(r, "loot: potions: check before: a potion she does not drink"));
        Assert.Equal(1, LinesWith(r, "loot: potions: check after: 1 potion(s) she does not drink left on 'Corpse of Tusker Slave' 0x80001101 ('Mana Elixir' 0x8C0E0102); held 0 -> 0 (m6-loot-potions-unused)"));
    }

    [Fact]
    public void M6_sprint_when_the_dance_does_not_cover_her_the_mana_tincture_is_looted_by_its_value_again()
    {
        var r = DanceRig(manaConversion: false);
        Assert.False(StaminaDanceRead(r));

        Assert.Equal(ScenarioStatus.Succeeded, r.Run(r.Scenario(new FakeWalk())));

        Assert.Contains(TinctureOnCorpse, r.Picked);
        Assert.True(r.View.State.Self.Inventory.Find(TinctureOnCorpse).Held);
        Assert.Equal(1, LinesWith(r, "loot: drinks: check before: kept: Mana Conversion is not trained"));
        Assert.Single(r.Log.Lines, l => l.Contains("loot: kept Mana Tincture value 500 burden 50 v/b 10 ", StringComparison.Ordinal) && !l.Contains("m6-loot-drinks-ditched", StringComparison.Ordinal));
        Assert.Equal(0, LinesWith(r, "loot: drinks: check after:"));
        Assert.DoesNotContain(ElixirOnCorpse, r.Picked); // the potion she does not drink is left whatever the dance reads
        Assert.Contains(DiamondOnCorpse, r.Picked);
        Assert.Equal(1, LinesWith(r, "loot: potions: check after: 1 potion(s) she does not drink left on 'Corpse of Tusker Slave' 0x80001101 ('Mana Elixir' 0x8C0E0102); held 0 -> 0 (m6-loot-potions-unused)"));
        Assert.Equal(0, LinesWith(r, "the rule was not honoured (m6-loot-potions-unused)"));
    }

    private static bool StaminaDanceRead(Rig r) => Lifestone.Client.Session.Scenarios.Journey.DrinkDitch.Now(r.View.State, r.Table, out _);
}

using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;
using Xunit;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// M6 sprint (<c>m6-drinks-ditched</c>, docs/session.md section 143; the owner's rule of 2026-11-14: while the stamina dance covers her mana, no potion is bought or kept, and those held are sold). Run 11
/// (<c>cache/m6/sprint/run11/step3-levelup.log</c>, 2026-11-21 UTC): the visit of 14:38:21.191 read <c>potions: ditched</c> and cut the tinctures to 0, and the way out at 14:46:20.890 read <c>the pack budget of the last visit cut its keep
/// 12 -&gt; 6 (m6-pack-room): the stop buys to 6</c> and bought 6 Health and 10 Mana Tinctures at Ludora the Healer (14:47:14.908, 54,013 ms); the next visit, 15:37:04.240, sold 6 and 3 of them. While the dance covers her mana the stop
/// buys no drink and is not made for one; when it does not, the stop buys as before, to the profile's keeps.
/// </summary>
public sealed partial class TownStockStopTests
{
    /// <summary>The rig with the stamina dance's shape (<see cref="DrinksDitchedShape"/>) on her: its rows in the rig's SpellTable, her book and her Mana Conversion, and its casts paid in the pack.</summary>
    private static RungRig DanceRig(int coins, bool manaConversion = true)
    {
        var t = Rig(coins);
        var table = DrinksDitchedShape.Table();
        foreach (var (id, info) in table)
        {
            t.Caster.Table[id] = info;
        }

        DrinksDitchedShape.Qualities(t.R.H.State, manaConversion);
        DrinksDitchedShape.Arrive(t.R, table, 0x80007300);
        return t;
    }

    /// <summary>The memory a ditched visit leaves (run 11's 14:38:21 visit: the dance covered her, so every drink's target was 0): the budget's keeps as <see cref="PackBudgetRule.Plan"/> gives them.</summary>
    private static IReadOnlyDictionary<uint, int> DitchedVisitKeeps()
    {
        IReadOnlyList<PackLine> lines =
        [
            new(HealthDrinks.TinctureWcid, "Health Tincture", PackLineKind.Town, 0, 12, 6, 50, true),
            new(ManaDrinks.TinctureWcid, "Mana Tincture", PackLineKind.Town, 0, 30, 10, 50, true),
        ];
        return PackBudgetRule.Plan(17_850, 100, 10_000, 0, lines, null, ditchDrinks: true).Keeps;
    }

    [Fact]
    public void M6_sprint_while_the_stamina_dance_covers_her_mana_the_way_out_buys_no_tincture_and_makes_no_stop_at_Dryreach()
    {
        var t = DanceRig(coins: 60_000);
        var context = t.Context(Burrow);
        PackRoomMemory.For(t.R.H.State).Visited(t.Now, new Dictionary<uint, int>(), DitchedVisitKeeps());
        Assert.True(StaminaDance.Covers(t.R.H.State, context.Spells, out var why), why);

        var (run, status) = t.RunStation(new RungChangeStation(), context);

        var tail = string.Join(" | ", t.Lines("town_stock").Select(l => l.Length > 400 ? l[..400] : l));
        Assert.True(status == ScenarioStatus.Succeeded, run.VerdictFields() + " | " + tail);
        Assert.Equal(0x01D4u, t.Landblock); // the way out went on into the Burrow
        Assert.DoesNotContain(Use("network-to-dryreach"), t.Events); // no detour: run 11 made it at 14:46:20 and again at 15:42:10
        Assert.Empty(t.Lines("the pack budget of the last visit cut its keep")); // a ditched drink's keep is not read
        Assert.DoesNotContain(t.Lines("town_stock: check before: in town-network"), l => l.Contains("Tincture", StringComparison.Ordinal)); // (the shape's level V casts burn a Gold Scarab, so Uziz's stop is planned: no drink)
        var health = Assert.Single(t.Lines("town_stock: no Health Tincture at Ludora the Healer in Dryreach (reason=ditched)"));
        Assert.Contains("the stamina dance covers her mana (the stamina dance pays: Revitalize Self VI restores 120 stamina", health, StringComparison.Ordinal);
        Assert.Contains("no drink is bought (m6-drinks-ditched): nothing is bought; said once a run, the way out goes on", health, StringComparison.Ordinal);
        Assert.Single(t.Lines("town_stock: no Mana Tincture at Ludora the Healer in Dryreach (reason=ditched)"));
        Assert.Null(context.Facts.TownStockFailure(HealthDrinks.TinctureWcid)); // not needed is no failure
    }

    /// <summary>
    /// When the dance does not cover her (here Mana Conversion untrained), the drinks come back as the profile has them: the stop is made, and it buys to the profile's keeps, 12 and 30, not to the 0 a ditched visit left (the rule of
    /// before bought to the trip lines, 6 and 10, from that 0).
    /// </summary>
    [Fact]
    public void M6_sprint_when_the_dance_does_not_cover_her_the_way_out_buys_the_tinctures_to_the_profiles_keeps()
    {
        var t = DanceRig(coins: 60_000, manaConversion: false);
        var context = t.Context(Burrow);
        PackRoomMemory.For(t.R.H.State).Visited(t.Now, new Dictionary<uint, int>(), DitchedVisitKeeps());
        Assert.False(StaminaDance.Covers(t.R.H.State, context.Spells, out _));

        var (run, status) = t.RunStation(new RungChangeStation(), context);

        Assert.True(status == ScenarioStatus.Succeeded, run.VerdictFields());
        Assert.Contains(Use("network-to-dryreach"), t.Events);
        Assert.Contains(t.R.H.Log.Lines, l => l.Contains("town_stock: check before: in town-network", StringComparison.Ordinal) && l.Contains("0 Health Tincture held, under the trip line 6: buys 12 of the 12", StringComparison.Ordinal)
            && l.Contains("0 Mana Tincture held, under the trip line 10: buys 30 of the 30", StringComparison.Ordinal));
        Assert.Empty(t.Lines("(reason=ditched)"));
    }
}

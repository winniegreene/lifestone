using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Xunit;

namespace Lifestone.Client.Tests.Session.Grounds;

/// <summary>
/// The owner's ruling of 2026-12-14 (docs/autopilot-rules.md, "She buys no Potion of Healing"): the Mana Potion 379 is stocked only on the grounds of the rungs whose band starts under level 15 (a rung's ground and its
/// alternates, <c>ladder/war-mage.json</c>), and on no other ground of the catalog, whether a rung names it or no rung does.
/// </summary>
public sealed class NoManaPotionStockTests
{
    private const int FirstLevelWithoutPotions = 15;

    private static HashSet<string> EarlyGrounds() =>
        LadderLoader.WarMage.Rungs
            .Where(r => r.Band.From < FirstLevelWithoutPotions)
            .SelectMany(r => new[] { r.GroundKey }.Concat(r.Alternates.Select(a => a.GroundKey)))
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);

    public static TheoryData<string> EveryGround()
    {
        var data = new TheoryData<string>();
        foreach (var ground in GroundCatalog.All)
        {
            data.Add(ground.Key);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(EveryGround))]
    public void A_ground_stocks_and_sells_the_Mana_Potion_only_when_a_rung_under_level_15_names_it(string key)
    {
        var ground = GroundCatalog.Get(key);
        var early = EarlyGrounds().Contains(key);
        var stocked = ground.Supplies.Stock.Any(l => l.Wcid == FighterKit.ManaPotionWcid);
        var sold = ground.Vendors.Any(v => v.Sells.Any(w => w.Wcid == FighterKit.ManaPotionWcid));
        Assert.Equal(early, stocked);
        Assert.Equal(early, sold);
        Assert.DoesNotContain(ground.TownStock, l => l.Wcid == FighterKit.ManaPotionWcid);
    }

    [Fact]
    public void The_four_grounds_of_levels_1_to_14_are_the_ones_that_keep_it()
    {
        Assert.Equal(["holtburg-outskirts", "holtburg-redoubt", "tusker-burrow", "tusker-retreat"], EarlyGrounds().Order(StringComparer.Ordinal));
    }
}

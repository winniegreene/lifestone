namespace Lifestone.Client.Tests.Repository;

/// <summary>
/// The way out's Mana Potion supply (docs/autopilot-rules.md, the Mana Potions section).
/// </summary>
public sealed class WayOutRecallRepositoryTests
{
    /// <summary>
    /// The potion rule's supply: every ground of a rung under level 15 carries a Mana Potion (the owner, 2026-12-14: no ground from level 15 on stocks it, NoManaPotionStockTests) (379) stock line with a trip line of at least one, so having none calls a trip, and a stop line of 0, so a missing potion never stops the run (the
    /// owner's ruling of 2026-11-24, docs/autopilot-rules.md "A missing supply never stops the climb").
    /// </summary>
    [Fact]
    public void Every_ladder_ground_under_level_15_carries_the_rules_mana_potion_line_with_no_trip_and_no_stop()
    {
        var grounds = Lifestone.Client.Session.Grounds.LadderLoader.WarMage.Rungs.Where(r => r.Band.From < 15).Select(r => r.GroundKey).OfType<string>().Distinct(StringComparer.Ordinal).ToArray();
        Assert.NotEmpty(grounds);
        Assert.All(grounds, key =>
        {
            var line = Assert.Single(Lifestone.Client.Session.Grounds.GroundCatalog.Get(key).Supplies.Stock, l => l.Wcid == Lifestone.Client.Session.Fighter.FighterKit.ManaPotionWcid);
            Assert.True(line.TripUnder == 0 && line.Keep == Lifestone.Client.Session.Autopilot.AutopilotSettings.DefaultPotionsToCarry && line.StopUnder == 0, $"{key}: Mana Potion keep {line.Keep}, trip under {line.TripUnder}, stop under {line.StopUnder}");
        });
    }
}

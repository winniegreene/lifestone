using System.Text.RegularExpressions;

namespace Lifestone.Client.Tests.Repository;

/// <summary>
/// The way out (the owner's ruling of 2026-11-24, <c>docs/autopilot-rules.md</c>, "The way out"): under the potion rule the last Mana Potion is the recall's. Every drink for mana finds its drink through
/// <c>ManaDrinks.Find</c>, which keeps it back; only the recall's own steps may ask <c>ManaDrinks.FindForRecall</c>, which spends it.
/// </summary>
public sealed class WayOutRecallRepositoryTests
{
    /// <summary>The recall's steps: the recall station's drink for its share before it starts, the fight's drink before a retreat, and the travel legs' drink before Lifestone Recall (the retreat's and the recall station's).</summary>
    private static readonly string[] RecallSteps =
    [
        "src/Lifestone.Client/Session/Autopilot/AutopilotScenario.RecallUnpaid.cs",
        "src/Lifestone.Client/Session/Scenarios/FightScenario.WayOut.cs",
        "src/Lifestone.Client/Session/Scenarios/Journey/TravelLegSafety.cs",
    ];

    private static readonly Regex Spender = new(@"ManaDrinks\.FindForRecall\(", RegexOptions.CultureInvariant);

    [Fact]
    public void Only_the_recalls_steps_spend_the_kept_mana_potion()
    {
        var found = CheckoutFiles.CSharpUnder("src/")
            .Where(path => Spender.IsMatch(CheckoutFiles.ReadCSharpCode(path)))
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(RecallSteps.Order(StringComparer.Ordinal), found);
    }

    /// <summary>
    /// The potion rule's supply: every ground of the ladder carries a Mana Potion (379) stock line with a trip line of at least one, so having none calls a trip, and a stop line of 0, so a missing potion never stops the run (the
    /// owner's ruling of 2026-11-24, docs/autopilot-rules.md "A missing supply never stops the climb").
    /// </summary>
    [Fact]
    public void Every_ladder_ground_keeps_a_mana_potion_line_that_trips_at_none_and_never_stops()
    {
        var grounds = Lifestone.Client.Session.Grounds.LadderLoader.WarMage.Rungs.Select(r => r.GroundKey).OfType<string>().Distinct(StringComparer.Ordinal).ToArray();
        Assert.NotEmpty(grounds);
        Assert.All(grounds, key =>
        {
            var line = Assert.Single(Lifestone.Client.Session.Grounds.GroundCatalog.Get(key).Supplies.Stock, l => l.Wcid == Lifestone.Client.Session.Fighter.FighterKit.ManaPotionWcid);
            Assert.True(line.TripUnder >= 1 && line.Keep >= line.TripUnder && line.StopUnder == 0, $"{key}: Mana Potion keep {line.Keep}, trip under {line.TripUnder}, stop under {line.StopUnder}");
        });
    }
}

using System.Text.RegularExpressions;

namespace Lifestone.Client.Tests.Repository;

/// <summary>
/// The in-fight potion (<c>--vitals-infight-potion</c>, on unless given off) is drunk by one asker, the hunt's keeper gate, over the keeper its station is given from the journey context. A keeper built elsewhere with the
/// default options (the buff scenario's, the heal station's fallback) is never asked, so the option's default changes nothing for it.
/// </summary>
public sealed class InFightPotionRepositoryTests
{
    private const string Scenarios = "src/Lifestone.Client/Session/Scenarios/";

    private static string[] FilesWith(string pattern) =>
        [.. CheckoutFiles.CSharpUnder("src/").Where(p => Regex.IsMatch(CheckoutFiles.ReadCSharpCode(p), pattern, RegexOptions.CultureInvariant)).Order(StringComparer.Ordinal)];

    [Fact]
    public void Only_the_hunts_keeper_gate_asks_for_an_in_fight_potion_and_its_keeper_is_the_journeys()
    {
        Assert.Equal([Scenarios + "HuntScenario.cs", "src/Lifestone.Client/Session/Vitals/VitalsKeeper.cs"], FilesWith(@"\bTryInFightPotion\("));
        Assert.Equal([Scenarios + "Journey/JourneyStations.cs"], FilesWith(@"\bKeeper = c\.Keeper\b"));
    }
}

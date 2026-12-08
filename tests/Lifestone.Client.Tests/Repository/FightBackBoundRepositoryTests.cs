using System.Text.RegularExpressions;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Repository;

/// <summary>
/// How long one fight-back of the skirmish may last has one owner: <see cref="Skirmish.FightBackSeconds"/>, its own constant. Every host of the skirmish (the travel legs, the quest steps, the heal station's harm run) runs its
/// fight-back through <see cref="Skirmish"/>, whose loop reads it; no host keeps a copy, and the bound borrows no other question's number.
/// </summary>
public sealed class FightBackBoundRepositoryTests
{
    private const string Owner = "src/Lifestone.Client/Session/Scenarios/Journey/Skirmish.cs";

    private static readonly Regex Declared = new(@"\bconst\s+double\s+FightBackSeconds\s*=\s*([^;]+);", RegexOptions.CultureInvariant);

    private static readonly Regex Read = new(@"\bFightBackSeconds\b", RegexOptions.CultureInvariant);

    private static readonly Regex Runs = new(@"\bSkirmish\.Run\(", RegexOptions.CultureInvariant);

    [Fact]
    public void The_fight_back_bound_is_one_constant_of_its_own_in_the_skirmish()
    {
        var declared = CheckoutFiles.CSharpUnder("src/")
            .SelectMany(path => Declared.Matches(CheckoutFiles.ReadCSharpCode(path)).Select(m => (Path: path, Value: m.Groups[1].Value.Trim())))
            .ToArray();
        var one = Assert.Single(declared);
        Assert.Equal(Owner, one.Path);
        Assert.Matches(@"^\d+(\.\d+)?$", one.Value); // a number of its own, not another question's bound by alias
        Assert.Equal(180.0, Skirmish.FightBackSeconds); // today's value, unchanged when it got its own constant
    }

    [Fact]
    public void Every_fight_back_of_the_skirmish_reads_the_one_bound()
    {
        var readers = CheckoutFiles.CSharpUnder("src/")
            .Where(path => !string.Equals(path, Owner, StringComparison.Ordinal) && Read.IsMatch(CheckoutFiles.ReadCSharpCode(path)))
            .ToArray();
        Assert.Empty(readers); // no host keeps a copy or a timer of its own under the name

        var hosts = CheckoutFiles.CSharpUnder("src/")
            .Where(path => Runs.IsMatch(CheckoutFiles.ReadCSharpCode(path)))
            .Select(path => path[(path.LastIndexOf('/') + 1)..])
            .ToArray();
        Assert.Contains("TravelLegSafety.cs", hosts);
        Assert.Contains("HealStations.Skirmish.cs", hosts);
        Assert.Contains(hosts, h => h.StartsWith("QuestStepLeg", StringComparison.Ordinal));
        Assert.Contains("> FightBackSeconds", CheckoutFiles.ReadCSharpCode(Owner), StringComparison.Ordinal); // the loop's one read, for every host
    }
}

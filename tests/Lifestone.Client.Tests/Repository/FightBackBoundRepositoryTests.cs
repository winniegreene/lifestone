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

    private static readonly Regex CapDeclared = new(@"\bconst\s+int\s+Max\w*FightBacks\b", RegexOptions.CultureInvariant);

    private static readonly Regex LeavesOnHealthHost = new(@"\bstring\?\s+ISkirmishHost\.LeaveDue\(", RegexOptions.CultureInvariant);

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

    /// <summary>
    /// The caps of the fight-back have one owner too: <see cref="Skirmish.MaxWalkFightBacks"/> and <see cref="Skirmish.MaxStationFightBacks"/>, read only through <see cref="Skirmish.FightBackCap"/> with her settings file's
    /// figures. Each host asks for the cap of its place, and only the travel leg leaves on health.
    /// </summary>
    [Theory]
    [InlineData("TravelLegSafety.cs", "false", true)]
    [InlineData("QuestStepLeg.cs", "false", false)]
    [InlineData("HealStations.cs", "true", false)]
    [InlineData("RungChangeStation.Recharge.cs", "true", null)]
    public void Each_cap_is_the_skirmishs_and_each_host_keeps_its_answer(string file, string station, bool? leavesOnHealth)
    {
        var journey = "src/Lifestone.Client/Session/Scenarios/Journey/";
        var declaring = CheckoutFiles.CSharpUnder("src/")
            .Where(path => CapDeclared.IsMatch(CheckoutFiles.ReadCSharpCode(path)))
            .ToArray();
        Assert.True(declaring.SequenceEqual([Owner]), string.Join(",", declaring)); // no host keeps a cap of its own
        Assert.Equal(8, Skirmish.MaxWalkFightBacks);
        Assert.Equal(3, Skirmish.MaxStationFightBacks);

        var code = CheckoutFiles.ReadCSharpCode(journey + file);
        if (station == "false")
        {
            Assert.Contains("Skirmish.OnWalk(S.State.OwnerFigures,", code, StringComparison.Ordinal);
            // A quest can also meet a hostile in the lane before a walk starts.
            var lane = "lane < Skirmish.FightBackCap(S.State.OwnerFigures, station: false)";
            Assert.Equal(file == "QuestStepLeg.cs", code.Contains(lane, StringComparison.Ordinal));
            Assert.DoesNotContain("Skirmish.FightBackCap(", code.Replace(lane, "", StringComparison.Ordinal), StringComparison.Ordinal);
            Assert.Contains("FightBackCap(figures, station: false)", CheckoutFiles.ReadCSharpCode(Owner), StringComparison.Ordinal);
        }
        else
        {
            Assert.Contains("Skirmish.FightBackCap(S.State.OwnerFigures, station: true)", code, StringComparison.Ordinal);
        }

        Assert.DoesNotMatch(@"\bSkirmish\.Max\w*FightBacks\b", code); // the place's own cap is the reader's fallback, read nowhere else

        var implementers = CheckoutFiles.CSharpUnder("src/")
            .Where(path => LeavesOnHealthHost.IsMatch(CheckoutFiles.ReadCSharpCode(path)))
            .Select(path => path[(path.LastIndexOf('/') + 1)..])
            .ToArray();
        Assert.Equal(["TravelLegSkirmishHost.cs"], implementers); // the null hosts take the interface's default
        Assert.Equal(leavesOnHealth is true, CheckoutFiles.ReadCSharpCode(journey + file).Contains("string? LeaveDue(", StringComparison.Ordinal)); // only the travel leg's own member
    }
}

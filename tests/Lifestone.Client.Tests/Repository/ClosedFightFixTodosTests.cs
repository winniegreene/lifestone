namespace Lifestone.Client.Tests.Repository;

/// <summary>The two names of the keeper fight-back row stay closed: the recovery's mana dance gives way to a hostile (AutopilotKeeperFightTests), and a tie without mana is a plain logged outcome of the bind station (J3bStationTests).</summary>
public sealed class ClosedFightFixTodosTests
{
    [Theory]
    [InlineData("keeper-fight-fix-phase")]
    [InlineData("m6-bind-tie-mana")]
    public void A_closed_TODO_name_is_in_no_source_file(string name)
    {
        var tag = "TODO(" + name;
        var holders = CheckoutFiles.CSharpUnder("src/")
            .Where(p => CheckoutFiles.ReadText(p).Contains(tag, StringComparison.Ordinal))
            .ToArray();

        Assert.Empty(holders);
    }
}

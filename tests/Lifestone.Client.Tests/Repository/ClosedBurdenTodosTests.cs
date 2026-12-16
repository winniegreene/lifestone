using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Tests.Repository;

/// <summary>The starter and Pathwarden burden names stay closed: the starter pack's burden is a table of the world SELECT's units (StarterPack), and a chest piece's burden is read from its own appraisal.</summary>
public sealed class ClosedBurdenTodosTests
{
    [Theory]
    [InlineData("m6-starter-burden")]
    [InlineData("m6-pathwarden-piece-burden")]
    public void A_closed_TODO_name_is_in_no_source_file(string name)
    {
        var tag = "TODO(" + name;
        var holders = CheckoutFiles.CSharpUnder("src/")
            .Where(p => CheckoutFiles.ReadText(p).Contains(tag, StringComparison.Ordinal))
            .ToArray();

        Assert.Empty(holders);
        Assert.DoesNotContain(tag, CheckoutFiles.ReadText("src/Lifestone.Client/Session/Quests/quests/pathwarden.json"), StringComparison.Ordinal);
    }

    [Fact]
    public void The_starter_pack_weighs_the_sum_of_its_weenies_units()
    {
        Assert.Equal(1_320, StarterPack.Burden); // 100 wands + 800 foci + 40 + 300 + 15 + 5 + 10 + 35 + 10 + 5
        Assert.Contains(StarterPack.Lines, l => l.Wcid == GearKit.PrismaticTaperWcid && l.UnitBurden == GearKit.PrismaticTaperBurden);
    }
}

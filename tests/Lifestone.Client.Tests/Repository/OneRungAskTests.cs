namespace Lifestone.Client.Tests.Repository;

/// <summary>
/// Every request to the rung's owner (<c>RungOwner</c>) carries the run's holds setting (<c>RungAsk.HoldsReportOnly</c>), so the fight's read, the dial's start and move-on and the death handler's corpse run read the gates
/// the same way. Without it the fresh sprint of 2026-11-24 stopped at level 10: the fight's read, given report-only holds, moved her to the Burrow, and the dial's move-on, given none, kept her on the outskirts and refused the
/// restart as a loop (run-fresh/one-window.log 20:08:55 UTC).
/// </summary>
public sealed class OneRungAskTests
{
    [Fact]
    public void Every_rung_ask_in_the_source_sets_the_holds_setting()
    {
        var asks = 0;
        foreach (var path in CheckoutFiles.CSharpUnder("src/"))
        {
            var text = CheckoutFiles.ReadText(path);
            for (var at = text.IndexOf("new RungAsk(", StringComparison.Ordinal); at >= 0; at = text.IndexOf("new RungAsk(", at + 1, StringComparison.Ordinal))
            {
                asks++;
                var end = text.IndexOf(';', at);
                var statement = text[at..(end < 0 ? text.Length : end)];
                Assert.True(statement.Contains("HoldsReportOnly", StringComparison.Ordinal), $"{path}: a RungAsk without HoldsReportOnly: {statement[..Math.Min(160, statement.Length)]}");
            }
        }

        Assert.True(asks >= 3, $"only {asks} RungAsk construction(s) found under src/: the scan no longer sees them");
    }
}

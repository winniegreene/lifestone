using System.Text.RegularExpressions;

namespace Lifestone.Client.Tests.Repository;

/// <summary>
/// The owner's ruling of 2026-11-24 (docs/autopilot-rules.md, "A missing supply never stops the climb"): no supply shortage ends the run. The counters build no stop verdict, and no path turns a line under its stop line, a
/// carried shortage or a failed buy into a run-ending stop: each is a loud warning by name, and the climb goes on.
/// </summary>
public sealed class SupplyNeverStopsRepositoryTests
{
    /// <summary>The shapes a supply stop took before the ruling: the counters' stop verdict, the audit's stop for a carried line, the stop after a failed buy-trip, and the fight's stop for a carried line.</summary>
    private static readonly Regex SupplyStop = new(
        @"new LogisticsVerdict\(LogisticsKind\.Stop\b|AuditStop\(carriedStop\b|Stop\(_buyTripStop\b|return string\.Create\([^;]*m5-carried-stock",
        RegexOptions.CultureInvariant);

    [Fact]
    public void No_supply_shortage_builds_a_run_ending_stop()
    {
        var found = CheckoutFiles.CSharpUnder("src/")
            .SelectMany(path => CheckoutFiles.Lines(CheckoutFiles.ReadCSharpCodeAndStrings(path)).Select((line, i) => (path, line, i)))
            .Where(x => SupplyStop.IsMatch(x.line))
            .Select(x => $"{x.path}:{x.i + 1}: {x.line.Trim()}")
            .ToArray();
        Assert.True(found.Length == 0, "A supply shortage ends the run again; the owner's ruling is a warning by name and the climb goes on:\n" + string.Join("\n", found));
    }
}

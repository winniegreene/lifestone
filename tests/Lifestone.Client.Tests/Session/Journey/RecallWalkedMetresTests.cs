using System.Globalization;
using System.Text.RegularExpressions;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// A run leg that retreats by Lifestone Recall measures what she walked, not the recall's teleport. Sprint m6r6 (<c>cache/m6/sprint/run-fresh-m6r6/one-window.log</c>), 2026-12-07T18:21:02.555 UTC: the run leg recalled from 0xF07E0040
/// to 0xA9B40019 and logged <c>metres=17094</c>, the verdict <c>walked_m=17277</c>: the map distance from the leg's start to the lifestone.
/// </summary>
public sealed partial class RungChangeTests
{
    /// <summary>The run's first walk takes her 30 m on and a Tusker Slave brings her health under the line there: she recalls. The run leg measures the 30 m to where she cast, and the verdict's walked metres hold no teleport.</summary>
    [Fact]
    public void A_run_leg_that_retreats_by_recall_measures_the_walk_to_the_cast_not_the_teleport()
    {
        var (t, ground) = RetreatRig(recall: true, line: 40);
        FirstRunAttacked(t, () =>
        {
            t.Attacker(0x80001944, "Tusker Slave", 3f, wcid: 999_999);
            t.Caster.SetHealth(10);
        });

        var (run, status) = t.RunStation(new RungChangeStation(), t.Context(ground));

        Assert.Equal(ScenarioStatus.Failed, status);
        Assert.Contains(" fail=retreat:run:recall ", run.VerdictFields(), StringComparison.Ordinal);
        var legs = string.Join(" || ", t.Lines("rung_change_leg: "));
        var leg = t.Lines("rung_change_leg: ").Last();
        Assert.True(leg.Contains(" kind=run ", StringComparison.Ordinal) && leg.Contains(" metres=30 ", StringComparison.Ordinal), legs);
        var sum = t.Lines("rung_change_leg: ").Sum(l => double.Parse(Regex.Match(l, @" metres=(\d+) ").Groups[1].Value, CultureInfo.InvariantCulture));
        var walked = double.Parse(Regex.Match(run.VerdictFields(), @"walked_m=(\d+) ").Groups[1].Value, CultureInfo.InvariantCulture);
        Assert.True(Math.Abs(walked - sum) <= t.Lines("rung_change_leg: ").Count, run.VerdictFields() + " || " + legs); // each leg's metres are printed rounded
    }
}

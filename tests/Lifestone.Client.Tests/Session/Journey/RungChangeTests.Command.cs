using System.Numerics;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>A travel leg's retreat for a role whose way home is /lifestone, which binds the hands for 15 seconds.</summary>
public sealed partial class RungChangeTests
{
    /// <summary>
    /// The leave is due on the run leg with an attacker on him. His health lasting the command, it is sent; not lasting it, he walks back to where the leg began, with none sent and the reason in the line. The leg asks once it is
    /// due, so it holds for every reason a leg retreats for.
    /// </summary>
    [Theory]
    [InlineData(null, 1, "recall", "retreat-failed:run:recall:no-teleport")] // this server answers no /lifestone
    [InlineData("/lifestone binds the hands for 15.1 s, which cost 40 health under 2.6/s, and 10 is left", 0, "walk-back", "retreat:run:walked-back")]
    public void His_leg_sends_the_command_only_while_his_health_lasts_it(string? tooShort, int sent, string way, string fail)
    {
        const uint Attacker = 0x80001944;
        var (t, ground) = RetreatRig(recall: false, line: 0);
        t.R.H.State.Policy = Policies.Swordsman();
        FirstRunAttacked(t, () =>
        {
            t.Attacker(Attacker, "Tusker Slave", 3f, wcid: 999_999);
            t.Caster.SetHealth(10);
        });
        var context = t.Context(ground);
        context.Facts.WalkLeave = (_, _, _) => "next-hit-kills at health 10/200 under the 50% line (walk)";
        context.Facts.WayHomeShort = _ =>
        {
            t.Kill(Attacker); // the way back is then clear
            return tooShort;
        };
        var (run, status) = t.RunStation(new RungChangeStation(), context);

        Assert.Equal((ScenarioStatus.Failed, sent), (status, t.R.H.Net.Of(FakeSendKind.TeleToLifestone).Count));
        Assert.Contains($" fail={fail} ", run.VerdictFields(), StringComparison.Ordinal);
        var line = Assert.Single(t.Lines("retreat on run: check before: "), l => l.Contains("-> way=" + way, StringComparison.Ordinal));
        Assert.True(tooShort is null || line.Contains(tooShort, StringComparison.Ordinal), line);
        Assert.Empty(t.Lines("retreat on run: the pound rule"));
    }
}

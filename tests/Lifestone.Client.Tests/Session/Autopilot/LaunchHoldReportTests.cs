using Lifestone.Client.Options;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;
using Lifestone.Net.Messages;
using Xunit;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// Live 2026-12-01 15:09:22, Dora at level 89: launched with <c>--autopilot-hold-grounds=tusker-armory</c> and <c>gates = ignore</c>, the dial put her on the Armory's alternate, the Holding. Her way out read the
/// launch hold as a judged hold that report mode turns into report-only, chose the Armory and stopped <c>rung-moved:armory</c>; the dial, which reads the launch hold whatever the mode, kept her on the Holding, and the host stopped
/// <c>failed:move-on-loop</c>. Proved here, with the way out's report-only read as the run makes it (<see cref="AutopilotScenario.ReportOnlyHands"/> over the process's holds): a launch hold binds at the way out under report mode,
/// so the way out and the dial both keep her on the Holding; without it report mode still lets her go to the Armory.
/// </summary>
public sealed class LaunchHoldReportTests
{
    private const string Armory = "tusker-armory";
    private const string Holding = "tusker-holding";
    private const uint HomeCell = 0xA9B40022; // where the way out of 15:09:22 read her

    private static Ladder L => LadderLoader.WarMage;

    private static AutopilotOptions Launched(bool holdArmory)
    {
        string[] args = holdArmory ? ["--autopilot-hold-grounds=" + Armory] : [];
        var o = AutopilotOptions.FromArguments(CommandLineArgument.ParseAll(args)) with { RungHoldsReportOnly = true }; // the file's gates = ignore
        Assert.Empty(o.Errors);
        Assert.True(o.RungHoldsReportOnly);
        return o;
    }

    /// <summary>Her qualities: Item Enchantment trained, War Magic specialised high.</summary>
    private static PlayerQualities Her()
    {
        var q = new PlayerQualities { IsKnown = true };
        q.Skills[MageTemplate.ItemEnchantment] = new SkillDesc(MageTemplate.ItemEnchantment, 21, 1, 2u, 0, 0u, 0, 0);
        q.Attributes[MageTemplate.Focus] = new AttributeDesc(MageTemplate.Focus, 0, 100, 0);
        q.Attributes[MageTemplate.Self] = new AttributeDesc(MageTemplate.Self, 0, 100, 0);
        q.Skills[MageTemplate.WarMagic] = new SkillDesc(MageTemplate.WarMagic, 340, 1, 3u, 0, 10u, 0, 0);
        return q;
    }

    private static readonly RungBuffRead AllUp = new(static _ => 8, static _ => 4);

    /// <summary>
    /// The way out's approach read as <c>AutopilotScenario.ApproachForRung</c> makes it under report mode: each ground's verdict as <c>ApproachNow</c> gives it (the Armory's approach survivable, as at 15:09:22.930, carrying
    /// the process's give-up; the Holding's survivable and open), handed on by <see cref="AutopilotScenario.ReportOnlyHands"/>.
    /// </summary>
    private static Func<string, ApproachVerdict?> WayOutRead(ApproachHolds holds) => ground =>
    {
        var verdict = ground is Armory or Holding ? new ApproachVerdict(true, ground, ground + "'s approach is survivable", null, []) { Abandoned = holds.AbandonedOf(ground) } : null;
        return AutopilotScenario.ReportOnlyHands(verdict, reportOnly: true, holds.OverReportOf(ground), holds.LaunchHeldOf(ground));
    };

    private static RungChoice WayOut(AutopilotOptions o) =>
        RungOwner.Decide(L, new RungAsk(89, HomeCell, Her(), static (_, _) => true, AllUp) { RunGround = Holding, Leaving = true, Approach = WayOutRead(o.ApproachHolds), AheadHeld = o.ApproachHolds.IsHeld, HoldsReportOnly = true });

    /// <summary>The dial's read as <c>AutopilotHostLogic.Asked</c> makes it: no approach, the process's holds, report mode; <paramref name="named"/> is the move-on's named rung, or null for the start.</summary>
    private static RungChoice Dial(AutopilotOptions o, string? named) =>
        RungOwner.Decide(L, new RungAsk(89, HomeCell, Her(), static (_, _) => true, null, named) { AheadHeld = o.ApproachHolds.IsHeld, HoldsReportOnly = true });

    [Fact]
    public void Under_report_mode_a_launch_hold_on_the_rungs_ground_binds_at_the_way_out_and_she_stays_on_the_alternate_the_dial_chose()
    {
        var o = Launched(holdArmory: true);
        Assert.NotNull(o.ApproachHolds.LaunchHeldOf(Armory));

        var start = Dial(o, named: null);
        Assert.Equal(("armory", Holding), (start.Decision.Rung?.Key, start.Ground?.Key)); // the dial's start: the Armory held at launch, its alternate the Holding

        var wayOut = WayOut(o);
        Assert.Equal(("armory", Holding, Holding), (wayOut.Decision.Rung?.Key, wayOut.Ground?.Key, wayOut.Alternate));
        Assert.Equal(LadderStepKind.Hunt, wayOut.Decision.Kind); // she leaves for the run's own ground: no rung-moved stop
        Assert.StartsWith("approach-abandoned:armory", wayOut.Reason, StringComparison.Ordinal);
        Assert.Contains("held for the session by --autopilot-hold-grounds (named at launch)", wayOut.Why, StringComparison.Ordinal);

        // the move-on of 15:09:22.936 (named=armory) gives the same ground: had a stop been made, the dial and the run agree, so no move-on loop
        Assert.Equal(Holding, Dial(o, named: "armory").Ground?.Key);
    }

    [Fact]
    public void Under_report_mode_with_no_launch_hold_the_way_out_still_lets_her_go_to_the_rungs_ground()
    {
        var o = Launched(holdArmory: false);
        Assert.Null(o.ApproachHolds.LaunchHeldOf(Armory));

        var wayOut = WayOut(o);
        Assert.Equal(("armory", Armory, LadderStepKind.Moved), (wayOut.Decision.Rung?.Key, wayOut.Decision.Rung?.GroundKey, wayOut.Decision.Kind)); // the rung's ground is another: rung-moved:armory, as before
        Assert.Equal("gate-open:armory", wayOut.Reason); // the way out's line of 15:09:22.930, which a launch hold now changes
        Assert.Null(wayOut.Alternate);
        Assert.Equal(Armory, Dial(o, named: "armory").Ground?.Key); // and the dial's move-on agrees
    }

    [Fact]
    public void Report_mode_hands_a_launch_hold_on_as_it_stands_an_open_verdict_as_it_stands_and_a_judged_hold_as_none()
    {
        var holds = Launched(holdArmory: true).ApproachHolds;
        var launch = new ApproachVerdict(true, Armory, "survivable", null, []) { Abandoned = holds.AbandonedOf(Armory) };
        Assert.Same(launch, AutopilotScenario.ReportOnlyHands(launch, reportOnly: true, overReport: null, holds.LaunchHeldOf(Armory)));
        Assert.True(launch.Holds);

        var measured = launch with { Ground = Holding, Abandoned = "the crossing's measure" }; // a run leg's give-up is a judgement: report-only
        Assert.Null(AutopilotScenario.ReportOnlyHands(measured, reportOnly: true, overReport: null, holds.LaunchHeldOf(Holding)));
        var unsafeOne = new ApproachVerdict(false, Holding, "not survivable", null, []);
        Assert.Null(AutopilotScenario.ReportOnlyHands(unsafeOne, reportOnly: true, overReport: null, holds.LaunchHeldOf(Holding)));

        var open = new ApproachVerdict(true, Holding, "survivable", null, []);
        Assert.Same(open, AutopilotScenario.ReportOnlyHands(open, reportOnly: true, overReport: null)); // an open verdict holds nothing and lets an alternate be taken

        // a run leg's give-up noted by the process is not a launch hold
        var leg = new ApproachHolds();
        leg.GiveUp(Holding, "the race was lost on the trip out");
        Assert.Null(leg.LaunchHeldOf(Holding));
    }

    /// <summary>
    /// A ground that failed her is given up over report-only (<c>AutopilotScenario.GroundFailed</c> passes the mark), and the way out hands that give-up on as it stands: it holds by name (<c>approach-abandoned</c>), also for a
    /// restarted run, whose journey facts are new and whose holds are the process's. A give-up with no mark (the crossing's measure) and an unsafe verdict hold nothing under report-only, and with the checks on every verdict stands.
    /// </summary>
    [Fact]
    public void Report_mode_hands_a_ground_that_failed_her_on_as_it_stands_and_a_measured_give_up_as_none()
    {
        var holds = new ApproachHolds();
        holds.GiveUp(Holding, "the race was lost on route by-refuge: scripted", overReport: true, kind: GroundFailure.LostRace);
        var abandoned = new ApproachVerdict(true, Holding, "survivable", null, []) { Abandoned = holds.GivenUpOf(Holding) };

        var handed = AutopilotScenario.ReportOnlyHands(abandoned, reportOnly: true, holds.OverReportOf(Holding));
        Assert.Same(abandoned, handed);
        Assert.True(handed!.Holds);
        Assert.Equal("approach-abandoned", handed.Kind);

        var measured = abandoned with { Abandoned = "the crossing's measure" };
        Assert.Null(AutopilotScenario.ReportOnlyHands(measured, reportOnly: true, overReport: null));
        var costly = new ApproachVerdict(false, Holding, "not survivable", null, []);
        Assert.Null(AutopilotScenario.ReportOnlyHands(costly, reportOnly: true, holds.OverReportOf(Holding))); // only an abandoned crossing is the exception
        Assert.Same(costly, AutopilotScenario.ReportOnlyHands(costly, reportOnly: false, overReport: null)); // the checks hold: as before
        Assert.Null(AutopilotScenario.ReportOnlyHands(null, reportOnly: true, holds.OverReportOf(Holding)));
    }
}

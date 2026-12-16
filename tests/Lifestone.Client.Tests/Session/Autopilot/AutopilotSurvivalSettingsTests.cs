using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Tests.Session.Journey;
using Xunit;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>The survival layer's hold limit and aside are the settings file's <c>survival_hold_seconds</c> and <c>survival_aside_seconds</c> (docs/automation-engine.md section 6).</summary>
public sealed class AutopilotSurvivalSettingsTests(ITestOutputHelper output)
{
    [Fact]
    public void The_hold_limit_and_the_aside_are_the_settings_files_and_default_to_6_and_30()
    {
        var w = new ApWorld(Den, output, atHome: false);
        var plain = new AutopilotScenario(new AutopilotOptions(), w.Factory, w.Context());
        Assert.Equal((6.0, 30.0), (plain.SubFloorLaneSeconds, plain.SurvivalAsideSeconds));

        var settings = AutopilotSettingsFile.Parse("[Settings]\nsurvival_hold_seconds = 12\nsurvival_aside_seconds = 90").Settings;
        var options = new AutopilotOptions { GroundRules = AutopilotGroundRules.Of("test.ini", settings) };
        var set = new AutopilotScenario(options, w.Factory, w.Context());
        Assert.Equal((12.0, 90.0), (set.SubFloorLaneSeconds, set.SurvivalAsideSeconds));
    }
}

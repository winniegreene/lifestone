using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// <c>m6-lineless-target</c>: a creature with no clear line, whose walk the tour answers with a hold each time, is set aside after <see cref="AutopilotSettings.DefaultTriesBeforeMovingOn"/> picks in a row (live 2026-12-06, Mount Lethe:
/// the same Virindi Observer 0x8000300B picked and skipped 441 times in 41 minutes while the tour held). Over the scripted caster; nothing here needs a server.
/// </summary>
public sealed partial class FightScenarioTests
{
    /// <summary>Fails before the rule (no set-aside; the blocked picks grow every second for good): three blocked picks answered by holds set the creature aside, and the picks stop sweeping its line.</summary>
    [Fact]
    public void A_creature_with_no_line_whose_walk_only_holds_is_set_aside_after_three_picks()
    {
        var r = new Rig();
        r.Add(TuskerGuid, TuskerSlave, FloorCell, 40);
        var walk = new FakeWalk { BlockedCell = FloorCell, KeepBlockedCell = true, TicksPerLeg = 1, Tour = new RecordingTour { Purpose = TourPurpose.Hold } };
        var scenario = ToTheFight(r, r.Scenario(walk));
        for (var i = 0; i < 200 && !scenario.LinelessSetAside.ContainsKey(TuskerGuid); i++)
        {
            r.Frame(scenario);
        }

        Assert.True(scenario.LinelessSetAside.ContainsKey(TuskerGuid), "the creature with no line is set aside");
        Assert.Equal(1, LinesWith(r, $"set aside: 0x{TuskerGuid:X8} (Tusker Slave) had no clear line in {AutopilotSettings.DefaultTriesBeforeMovingOn} picks in a row and the walk held each time"));
        Assert.Equal(AutopilotSettings.DefaultTriesBeforeMovingOn, scenario.Tally.BlockedPicks);

        for (var i = 0; i < 100; i++)
        {
            r.Frame(scenario);
        }

        Assert.Equal(AutopilotSettings.DefaultTriesBeforeMovingOn, scenario.Tally.BlockedPicks); // out of the pick: its line is not swept again
    }

    /// <summary>A pick whose walk is a leg (a walk may bring a line) is no run of holds: the creature stays in the pick.</summary>
    [Fact]
    public void A_creature_with_no_line_whose_walk_is_a_leg_stays_in_the_pick()
    {
        var r = new Rig();
        r.Add(TuskerGuid, TuskerSlave, FloorCell, 40);
        var walk = new FakeWalk { BlockedCell = FloorCell, KeepBlockedCell = true, TicksPerLeg = 1, Tour = new RecordingTour { Purpose = TourPurpose.Presumed } };
        var scenario = ToTheFight(r, r.Scenario(walk));
        for (var i = 0; i < 200; i++)
        {
            r.Frame(scenario);
        }

        Assert.True(scenario.Tally.BlockedPicks > AutopilotSettings.DefaultTriesBeforeMovingOn, $"{scenario.Tally.BlockedPicks} blocked picks");
        Assert.Empty(scenario.LinelessSetAside);
        Assert.Equal(0, LinesWith(r, "set aside:"));
    }
}

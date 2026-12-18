using Lifestone.Client.Movement;
using Lifestone.Client.Movement.Checks;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Tests.Repository;

/// <summary>The values the one owners of the small folded constants hold (docs/automation-engine.md section 8); each caller asks the owner by name.</summary>
public sealed class FoldedConstantOwnersTests
{
    [Fact]
    public void Each_owner_holds_the_value_its_callers_had_typed()
    {
        Assert.Equal(3.0, PlayerMovementController.ServerMoveToNoProgressSeconds); // the hop's walk-to-use stall, was PortalHopLeg's own 3.0
        Assert.Equal(0.5f, PlayerMovementController.ServerMoveToProgressMetres); // was PortalHopLeg's own 0.5
        Assert.Equal(192f, JourneyRunLeg.KeepOffReachMetres); // was PortalHopLeg's taker reach
        Assert.Equal(4.0f, RouteWalk.RunningMetresPerSecond); // was the frame check's own 4.0
        Assert.Equal(6, BuffReach.BookTop); // was EverySpellPlan's own top level
        Assert.Equal(3600, BuffBotRule.HourSeconds); // was the fee's typed hour
        Assert.Equal(3300, BuffBotRule.FreshSecondsFor(Lifestone.Client.Session.Mage.BuffOptions.DefaultRebuffMarginSeconds)); // was typed apart from the hour and the margin; now the hour less the run's re-buff margin (default 300 s)
        Assert.Equal(0.3f, HuntScenario.RetreatShareFor(HuntWeapon.Melee)); // was the hunt's own 0.3f
        Assert.Equal(0.5f, HuntScenario.RetreatShareFor(HuntWeapon.Missile)); // the missile hunt's own line, unchanged
    }

    [Fact]
    public void Each_folded_figure_has_one_owner_and_every_caller_reads_it()
    {
        Assert.Equal(0.3, FightScenario.FightMeanWeight);
        Assert.Equal(FightScenario.FightMeanWeight, AutopilotScenario.TripMeanWeight); // was the trip's own 0.3
        Assert.Equal(6, VitalsPolicy.MaxRevitalizeCasts);
        Assert.Equal(VitalsPolicy.MaxRevitalizeCasts, FightRefill.MaxCastsInARow); // was the refill's own 6
        Assert.Equal(VitalsPolicy.MaxRevitalizeCasts, BuffCycle.PassRevitalizeLimit); // was the pass's own 6
        Assert.Equal(5, GearKit.MinimumStack);
        Assert.Equal(GearKit.MinimumStack, FighterComponents.MinimumStack); // was the fighters' own 5
        Assert.Equal(3, XpSpendRule.MaxCallsPerSpend);
        Assert.Equal(XpSpendRule.MaxCallsPerSpend, LevelUpSpend.MaxCalls); // was the level-up's own 3
        Assert.Equal(XpSpendRule.MaxCallsPerSpend, LogisticsStation.MaxXpCalls); // was the station's own 3
        Assert.Equal(8, FightScenario.SidestepDirections);
        Assert.Equal(FightScenario.SidestepDirections, Skirmish.LineStepDirections); // was the skirmish's own 8
        Assert.Equal(0.5, ItemManaKeeper.RefillBelow);
        Assert.Equal(ItemManaKeeper.RefillBelow, GearRecharge.RechargeBelow); // was the fighters' own 0.5
    }

    /// <summary>
    /// The ten places that gave a thing three tries and went on read her settings file's one figure (<c>tries_before_moving_on</c>, <c>OwnerFigures.TriesBeforeMovingOn</c>), none a constant of its own: each file reads it in its code,
    /// and no file but the owner's holds a try count of 3.
    /// </summary>
    [Theory]
    [InlineData("Scenarios/FightScenario.cs", "misses before walking")]
    [InlineData("Scenarios/FightScenario.Emergency.cs", "misses before walking: a resisted bolt")]
    [InlineData("Scenarios/HuntScenario.cs", "the missile hunt's environment misses")]
    [InlineData("Scenarios/FightScenario.Castable.cs", "the same refusal in a row")]
    [InlineData("Scenarios/FightScenario.Lineless.cs", "picks of a creature with no clear line")]
    [InlineData("Scenarios/FightScenario.LifeThrough.cs", "life casts that did not land")]
    [InlineData("Vitals/WalkStops.cs", "the stops a stalled walk looks back over: the caller passes it (the walks read the figure)")]
    [InlineData("Scenarios/Journey/Skirmish.cs", "the shared window of walk stops")]
    [InlineData("Scenarios/Journey/TravelLegSafety.cs", "the walk's window of stops")]
    [InlineData("Scenarios/Journey/QuestStepLeg.cs", "the quest walk's window of stops")]
    [InlineData("Scenarios/FightScenario.Pull.cs", "the legs to the pull's stand")]
    [InlineData("Autopilot/AutopilotScenario.JobNeeds.cs", "the errand's failed walks")]
    [InlineData("Autopilot/AutopilotScenario.BuffBot.cs", "the home stop at the buff bot")]
    [InlineData("Scenarios/DeathScenario.Order.cs", "the death's stop at the buff bot")]
    [InlineData("Scenarios/Journey/LogisticsStation.cs", "the trip's stop at the buff bot")]
    [InlineData("Scenarios/FightScenario.Opener.cs", "the casts of a target's opener")]
    [InlineData("Scenarios/Journey/Skirmish.LifeStrike.cs", "the travel fight-back's life casts")]
    public void Each_place_that_gives_a_thing_a_few_tries_reads_her_settings_files_figure(string file, string place)
    {
        var path = "src/Lifestone.Client/Session/" + file;
        var code = CheckoutFiles.ReadCSharpCode(path);
        if (file is "Scenarios/Journey/TravelLegSafety.cs" or "Scenarios/Journey/QuestStepLeg.cs")
        {
            Assert.Contains("Skirmish.OnWalk(S.State.OwnerFigures,", code, StringComparison.Ordinal);
            Assert.DoesNotContain("WalkStops.Judge(", code, StringComparison.Ordinal);
            return;
        }

        if (file == "Vitals/WalkStops.cs")
        {
            Assert.Matches(@"\bint window\b", code); // a pure rule: the caller passes the window in
            Assert.DoesNotMatch(@"\bconst int \w*Stops\w*\s*=", code);
            return;
        }

        Assert.True(code.Contains("TriesBeforeMovingOn", StringComparison.Ordinal), $"{place}: {path} does not read her settings file's tries before she moves on");
        Assert.DoesNotMatch(@"\bconst int \w*(Tries|Repeats|Holds|BeforeWalking|BeforeAside|BeforeSetAside)\w*\s*=\s*3\b", code);
    }

    [Fact]
    public void The_one_figure_has_one_owner_at_3_and_every_old_name_is_gone()
    {
        Assert.Equal(3, AutopilotSettings.DefaultTriesBeforeMovingOn);
        Assert.Equal(10, AutopilotSettings.MaxTriesBeforeMovingOn);
        Assert.Equal(AutopilotSettings.DefaultTriesBeforeMovingOn, new AutopilotSettings().TriesBeforeMovingOn);
        Assert.Equal(AutopilotSettings.DefaultTriesBeforeMovingOn, Lifestone.Client.Session.Contracts.OwnerFigures.Defaults.TriesBeforeMovingOn);
        Assert.Equal(2 * AutopilotSettings.DefaultTriesBeforeMovingOn, WalkStops.LongWindow(AutopilotSettings.DefaultTriesBeforeMovingOn)); // the long window of a walk's stops is twice the figure, 6 at the default as before

        var old = new System.Text.RegularExpressions.Regex(@"\b(MissesBeforeWalking|BlockedBeforeWalking|RefusalRepeats|LinelessHoldsBeforeSetAside|LifeThroughMissesBeforeAside|PullWalkTries|LadderErrandWalkTries|StopTries|StallStops|LongStallStops|OpenerTries|OpenerTriesOption|DefaultOpenerTries|MaxOpenerTries)\b");
        var found = CheckoutFiles.CSharpUnder("src/").Where(path => old.IsMatch(CheckoutFiles.ReadCSharpCode(path))).ToArray();
        Assert.True(found.Length == 0, string.Join(", ", found)); // no code names a retired constant: the figure is read, not copied
    }

    [Theory]
    [InlineData(null, 2700)]
    [InlineData(100.0, 100)]
    public void The_start_pass_margin_is_the_options_margin_else_one_buff_cycle(double? margin, double expected) =>
        Assert.Equal(expected, new BuffOptions { StartMarginSeconds = margin }.StartPassMarginSeconds);
}

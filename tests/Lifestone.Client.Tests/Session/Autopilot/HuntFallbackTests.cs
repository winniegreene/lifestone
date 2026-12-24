using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Travel;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

public sealed class HuntFallbackTests(ITestOutputHelper output)
{
    private const string Abode = LeaseLadderTests.Abode;
    private const string Cave = "tusker-cave";
    private const string Den = "black-spawn-den-aluvian";

    [Fact]
    public void A_reconnect_with_an_empty_rating_replaces_the_hunt_after_self_defence()
    {
        const string armory = "tusker-armory";
        var w = new ApWorld(armory, output, atHome: false);
        w.Level(81);
        w.OwnKit();
        CreatureStands(w, w.Ground, metres: 4);
        var options = new AutopilotOptions { Job = AutopilotJob.LevelUp, Level = 126, LadderQuests = false };
        var gate = options.FirstPick;
        gate.Arm(w.Trip.Context().Log, () => { });
        gate.Picked(Pick(armory, 1));
        Assert.False(gate.Holding);
        Assert.True(gate.Unavailable(armory));

        // The reconnect in the Armory cleared the attackers before it had a voluntary target.
        w.Factory.FailWith = spec =>
        {
            if (spec.Kind != StationKinds.DenFight)
            {
                return null;
            }

            CreatureGone(w);
            return $"fight: no eligible target on {armory} for the current hunt";
        };
        var run = w.Autopilot(options);
        var arrows = new List<AutopilotTransition>();
        run.StateChanged = arrows.Add;
        w.Run(run, _ => arrows.Any(a => a.From == AutopilotState.Fight), frames: 500);
        Assert.Contains(arrows, a => a.From == AutopilotState.Fight && a.To == AutopilotState.Travel
            && a.Why.Contains("replace the unavailable hunt", StringComparison.Ordinal));
        Assert.Single(w.Factory.Made, s => s.Kind == StationKinds.DenFight);
        Assert.Null(run.StopName);
    }

    // one-window.log, 2026-12-19 16:44:34 UTC. The den had a recall-or-tie
    // row and no entry. This must hold for every dungeon with that shape.
    [Fact]
    public void A_route_row_is_not_proof_of_an_entrance()
    {
        foreach (var dungeon in GroundCatalog.All.Where(g => g.Kind == GroundKind.Dungeon))
        {
            var missing = dungeon with { Entry = null };
            Assert.StartsWith("portal:no-entry:", missing.HuntEntryRefusal(24, ignoreGates: true), StringComparison.Ordinal);
            var route = TravelRoutes.Default.ForHunt(missing, 24, false);
            Assert.Null(route.Route);
            Assert.False(route.AllowsHunt(missing, ignoreGates: true));
        }

        var outdoors = GroundCatalog.Get("holtburg-outskirts");
        Assert.True(TravelRoutes.Default.ForHunt(outdoors, 6).AllowsHunt(outdoors));
    }

    [Fact]
    public void The_den_is_rated_with_the_walk_from_town_only_after_the_portal_opens()
    {
        var den = GroundCatalog.Get(Den);
        var routes = TravelRoutes.Default;
        Assert.Equal(TravelOutcome.Refused, routes.ForHunt(den, 19).Outcome);
        var route = Assert.IsType<TravelRoute>(routes.ForHunt(den, 20).Route);
        Assert.Equal(den.Entry!.Guid, route.Run!.EntryGuid);
        Assert.Equal("by-fort-tethana", route.Key);
        Assert.True(routes.ForHunt(den, 71).AllowsHunt(den));
    }

    [Fact]
    public void The_recorded_ranking_skips_a_held_den_then_moves_down_the_list_as_routes_fail()
    {
        var c = LeaseLadderTests.Climb(output);
        c.Press();
        c.Run(x => x.FightsOn(Abode));
        var run = c.Logic.Scenario!;
        c.Options.ApproachHolds.GiveUp(Abode, "retreat");
        c.Options.ApproachHolds.GiveUp(Den, "unreachable");
        // XP/hour in one-window.log, 2026-12-19 16:44:34 UTC, level 24.
        RatedGround[] rows =
        [
            new(Den, Den, 3078080, 0, true, false, "recall-or-tie"),
            new(Cave, Cave, 1307193, 0, true, false, "by-facility-hub"),
            new("tusker-cavern", "Cavern", 1110381, 0, true, false, "by-facility-hub"),
            new("tusker-lodge", "Lodge", 879321, 0, true, false, "by-facility-hub"),
        ];

        GroundPick Next() => GroundPickRule.Decide(RatingPlayMode.On, Abode, rows, true, false,
            held: key => run.RatingRefusal(key, 24), incumbent: Abode);

        foreach (var key in new[] { Cave, "tusker-cavern", "tusker-lodge" })
        {
            var pick = Next();
            Assert.Equal(key, pick.Best?.Key);
            Assert.True(pick.Wants);
            c.Options.ApproachHolds.GiveUp(key, "unreachable");
        }
        Assert.Null(Next().Best);
    }

    private static GroundPick Pick(string today, int pass, params string[] keys)
    {
        var rows = keys.Select((k, i) => new RatedGround(k, k, 100 - i, 1, true, false, "scripted")).ToArray();
        return GroundPickRule.Decide(RatingPlayMode.On, today, rows, true, false) with
        {
            Level = LeaseLadderTests.Level,
            Pass = pass,
            HuntKinds = rows.ToDictionary(r => r.Key, r => (IReadOnlySet<uint>)new HashSet<uint> { 1 }),
        };
    }

    [Fact]
    public void A_refused_switch_from_a_held_ground_can_take_the_next_pick_before_departure()
    {
        var c = LeaseLadderTests.Climb(output, stock: [Cave]);
        var log = c.World.Trip.Context().Log;
        var gate = c.Options.FirstPick;
        var asks = 0;
        var replacements = 0;
        gate.Arm(log, () => asks++, () => replacements++);
        var change = new RatedSwitch(RatingPlayMode.On, c.Options.Leases, log);
        c.Press();
        c.Run(_ => asks > 0);
        var run = c.Logic.Scenario!;
        Assert.Equal(Abode, run.Ground.Key);
        const string closed = "tusker-armory";
        Assert.StartsWith("portal:", run.RatingRefusal(closed, LeaseLadderTests.Level), StringComparison.Ordinal);
        Assert.Null(run.RatingRefusal(Cave, 24));
        c.Options.ApproachHolds.GiveUp(Abode, "retreat");

        void Offer(GroundPick? pick)
        {
            change.Tick(new RatedSwitchNow(pick, Abode, Abode, LeaseLadderTests.Level, true, true,
                run.Order, run.AskOrder, run.CancelOrder, () => replacements++));
            if (pick is not null)
            {
                gate.Picked(pick);
            }
        }

        // Force a stale pick past preflight to exercise the take-time refusal.
        Offer(Pick(Abode, 1, closed, Cave));
        c.Run(_ => replacements > 0, frames: 10);
        Assert.Equal(1, replacements);
        Assert.True(gate.Holding);
        Assert.Equal(AutopilotMode.Running, c.Logic.Mode);
        Offer(null);
        Offer(Pick(Abode, 2, Cave, "tusker-lodge"));
        c.Run(x => x.FightsOn(Cave));
        c.Print();
        Assert.True(c.FightsOn(Cave));
        Assert.DoesNotContain(closed, c.Grounds);
        Assert.Empty(c.Stopped);
    }

    [Theory]
    [InlineData("gate:entry:closed")]
    [InlineData("walk:blocked")]
    [InlineData(null)]
    public void A_failed_outward_journey_sets_aside_its_destination_and_recovers_at_home(string? failure)
    {
        var c = LeaseLadderTests.Climb(output, stock: [Cave]);
        var original = c.World.Factory.Script!;
        var attempts = 0;
        c.World.Factory.Script = spec =>
        {
            if (c.Ground.Key == Abode && spec.Kind == StationKinds.RungChange &&
                spec.Arguments[RungChangeStation.DirectionArgument] != "home")
            {
                attempts++;
                // Success without movement also fails the arrival check.
                return new ScriptedRun(spec.Name, _ => failure is null ? ScenarioStatus.Succeeded : ScenarioStatus.Failed,
                    () => $"ground={Abode} fail={failure ?? "none"} direction=out") { Failure = failure };
            }
            return original(spec);
        };
        var gate = c.Options.FirstPick;
        var asked = false;
        var retry = 0;
        gate.Arm(c.World.Trip.Context().Log, () => asked = true, () => retry++);
        c.Press();
        c.Run(_ => asked);
        gate.Picked(Pick(Abode, 1, Abode));
        c.Run(_ => retry > 0);
        Assert.Equal(1, retry);
        Assert.Equal(GroundFailure.TripOutFailed, c.Options.ApproachHolds.KindOf(Abode));
        Assert.True(gate.Holding);

        var run = c.Logic.Scenario!;
        var change = new RatedSwitch(RatingPlayMode.On, c.Options.Leases, c.World.Trip.Context().Log);
        var next = Pick(Abode, 2, Cave);
        change.Tick(new RatedSwitchNow(next, Abode, Abode, LeaseLadderTests.Level, true, true,
            run.Order, run.AskOrder, run.CancelOrder, () => retry++));
        gate.Picked(next);
        c.Run(x => x.FightsOn(Cave));
        c.Print();
        Assert.True(c.FightsOn(Cave));
        Assert.Equal(1, attempts);
        Assert.Empty(c.Stopped);
    }

    [Fact]
    public void Failure_on_a_replacement_ends_its_lease_and_she_takes_a_third_ground()
    {
        const string second = LeaseLadderTests.Quarters;
        var c = LeaseLadderTests.Climb(output, stock: [Cave]);
        var original = c.World.Factory.Script!;
        var attempts = 0;
        c.World.Factory.Script = spec =>
        {
            if (c.Ground.Key == second && (spec.Kind == StationKinds.DenTravel ||
                (spec.Kind == StationKinds.RungChange && spec.Arguments[RungChangeStation.DirectionArgument] != "home")))
            {
                attempts++;
                return new ScriptedRun(spec.Name, _ => ScenarioStatus.Failed,
                    () => $"ground={second} fail=walk:blocked direction=out") { Failure = "walk:blocked" };
            }
            return original(spec);
        };

        var log = c.World.Trip.Context().Log;
        var gate = c.Options.FirstPick;
        var change = new RatedSwitch(RatingPlayMode.On, c.Options.Leases, log);
        var asked = false;
        var refresh = false;
        gate.Arm(log, () => asked = true, () => refresh = true);
        c.Press();
        c.Run(_ => asked);
        c.Options.ApproachHolds.GiveUp(Abode, "retreat");
        var pick = Pick(Abode, 1, second, Cave);

        void AfterFrame(AutopilotMoveOnLoopTests.Climb game)
        {
            if (game.Logic.Scenario is not { } run)
            {
                return;
            }
            var home = AutopilotScenario.Classify(game.World.Trip.View.State, run.Ground) == AutopilotPlace.Home;
            var own = change.Lease is { Steers: true } ? run.RungDisplacedGround ?? Abode : run.Ground.Key;
            if (refresh || pick.Today != own)
            {
                refresh = false;
                pick = c.Options.ApproachHolds.GivenUpOf(second) is null
                    ? Pick(own, pick.Pass + 1, second, Cave)
                    : Pick(own, pick.Pass + 1, Cave);
            }
            change.Tick(new RatedSwitchNow(pick, run.Ground.Key, own, LeaseLadderTests.Level, home, true,
                run.Order, run.AskOrder, run.CancelOrder, () => refresh = true));
            gate.Picked(pick);
        }

        AfterFrame(c);
        c.Run(x => x.FightsOn(Cave), each: AfterFrame);
        c.Print();
        Assert.Equal(1, attempts);
        Assert.Equal(GroundFailure.TripOutFailed, c.Options.ApproachHolds.KindOf(second));
        Assert.True(c.FightsOn(Cave));
        Assert.Empty(c.Stopped);
    }

    [Fact]
    public void Exhaustion_waits_at_home_and_rechecks_without_repeating_the_same_bad_pick()
    {
        var c = LeaseLadderTests.Climb(output);
        var gate = c.Options.FirstPick;
        var asked = false;
        var retry = 0;
        gate.Arm(c.World.Trip.Context().Log, () => asked = true, () => retry++);
        c.Press();
        c.Run(_ => asked);
        var none = Pick(Abode, 1);
        gate.Picked(none);
        c.Run(_ => retry > 0, frames: 1000, each: _ => { if (retry == 0) gate.Picked(none); });
        Assert.Equal(1, retry);
        Assert.Empty(c.Stopped);
        gate.Picked(Pick(Abode, 2, Abode));
        c.Run(x => x.FightsOn(Abode));
        Assert.True(c.FightsOn(Abode));
    }
}

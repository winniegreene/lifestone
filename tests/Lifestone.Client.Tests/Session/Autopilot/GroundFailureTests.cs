using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The one rule for a ground that fails her (docs/autopilot-rules.md, "A ground that fails her is set aside once for a buff cycle"), over the scripted ACE of <see cref="AutopilotRig"/>: a retreat on the ground, a retreat on the
/// trip out, a lost race, a walk that gave up and a death each set the ground aside at the first, for one buff cycle, with one calibration-miss line; an order's hunt on it ends failed by name; the ground comes back only when
/// <see cref="SetAsides.CycleSeconds"/> have passed.
/// </summary>
public sealed class GroundFailureTests(ITestOutputHelper output)
{
    private const string Armory = "tusker-armory";

    private const string Ground = Temple;

    public static TheoryData<GroundFailure> AllKinds => new() { GroundFailure.FightRetreat, GroundFailure.TripOutRetreat, GroundFailure.LostRace, GroundFailure.WalkGaveUp, GroundFailure.Death };

    /// <summary>The options a run is made with, and the lease an order's hunt on the ground arms (null: none).</summary>
    private static AutopilotOptions Options(HuntLease? lease)
    {
        var options = new AutopilotOptions();
        if (lease is not null)
        {
            options.Leases.Arm(lease);
        }

        return options;
    }

    /// <summary>A world on the ground whose vitals are read (each maximum 100), as <see cref="AutopilotRetreatTests"/> makes it.</summary>
    private ApWorld OnTheGround(out Action<uint> health, out Action hit)
    {
        var w = new ApWorld(Ground, output, atHome: false);
        var r = w.Trip.Vendor.H.R;
        r.Reducer.OnPlayerDescription(
            r.Context,
            new GameEventHeader(WorldActionRig.Player, 90, GameEventTypes.PlayerDescription),
            new PlayerDescriptionMsg { Inventory = [.. w.Trip.View.State.Self.Inventory.Pack.Select(e => new ContentDesc(e.Guid, e.ContainerType))], Vitals = [new VitalDesc(1, 100, 0, 0, 100), new VitalDesc(3, 100, 0, 0, 100), new VitalDesc(5, 100, 0, 0, 100)] });
        byte sequence = 0;
        health = points => w.Trip.Vendor.R.Raw(AceWireWriters.PrivateUpdateAttribute2ndLevel(++sequence, 2, points));
        hit = () => w.Trip.Vendor.R.Server((p, seq) => AceM3Writers.DefenderNotification(p, seq, "Tusker Guard", 4, 0.1, 6, 4, false, 0));
        return w;
    }

    /// <summary>
    /// Drives <paramref name="kind"/> <paramref name="failures"/> times in one world, over a run built with <paramref name="options"/>, and returns the ground it failed on. A retreat and a death happen on the ground; the others on
    /// the trip out from home, whose rung change fails by the name the kind's leg gives it (a walk that gave up writes its own give-up before the station ends, as <c>TravelLegCrossing</c> does).
    /// </summary>
    private (ApWorld W, AutopilotScenario Autopilot, string Ground) Drive(GroundFailure kind, AutopilotOptions options, int failures = 1)
    {
        if (kind is GroundFailure.FightRetreat or GroundFailure.Death)
        {
            var w = OnTheGround(out var health, out var hit);
            var autopilot = w.Autopilot(options);
            var died = 0;
            w.Run(
                autopilot,
                a => kind == GroundFailure.FightRetreat ? a.Retreats >= failures : died >= failures && a.Cycles >= failures,
                perFrame: a =>
                {
                    if (a.State == AutopilotState.Fight && a.CurrentRun is IStoppableFight { Kills: >= 1 } && (kind == GroundFailure.FightRetreat ? a.Retreats < failures : died < failures && died == a.Cycles))
                    {
                        if (kind == GroundFailure.Death)
                        {
                            died++;
                            w.Trip.Vendor.H.R.Bus.Publish(new PlayerDied("You have been slain by a scripted blow!", 0, DeathNoticeSource.VictimNotification));
                        }
                        else
                        {
                            health(40); // under the derived 50% line: only the retreat rule stops the fight
                            hit();
                        }
                    }
                    else if (a.State == AutopilotState.Upkeep)
                    {
                        health(100);
                    }
                });
            return (w, autopilot, Ground);
        }

        var home = new ApWorld(Armory, output);
        JourneyContext? context = null;
        home.Prime = c => context = c;
        if (kind == GroundFailure.LostRace)
        {
            return DriveLostRace(home, () => context!, options, failures);
        }

        var made = 0;
        home.Factory.FailWith = spec =>
        {
            if (spec.Kind != StationKinds.RungChange || ++made > failures)
            {
                return null;
            }

            context!.Facts.RouteOut = (Armory, "by-facility-hub-barracks"); // the plan out the rung change makes before its legs run
            if (kind == GroundFailure.WalkGaveUp)
            {
                context!.Facts.Holds.GiveUp(Armory, "she will not reach the portal above the reserve: scripted", kind: GroundFailure.WalkGaveUp); // the leg's own give-up, before its retreat ends the station
            }

            return "retreat:run:recall: scripted";
        };
        var run = home.Autopilot(options);
        home.Run(run, _ => home.Lines.Count(l => l.StartsWith("autopilot recovery: the trip out retreated: ", StringComparison.Ordinal)) >= failures); // the station failed and the scenario answered
        return (home, run, Armory);
    }

    /// <summary>
    /// A race lost on the trip out as the survival layer ends it: the rung change out stays under way (the plan out names its route) until the layer's leave for the lost race ends it
    /// (<see cref="AutopilotScenario.RaceLeaveForTest"/>, once for each of <paramref name="failures"/> runs of the station), and she goes home by the recall.
    /// </summary>
    private (ApWorld W, AutopilotScenario Autopilot, string Ground) DriveLostRace(ApWorld home, Func<JourneyContext> context, AutopilotOptions options, int failures)
    {
        home.Factory.Script = spec =>
        {
            if (spec.Kind != StationKinds.RungChange)
            {
                return null;
            }

            context().Facts.RouteOut = (Armory, "by-facility-hub-barracks"); // the plan out the rung change makes before its legs run
            return new ScriptedRun(spec.Name, _ => null, () => $"ground={Armory} route=by-facility-hub-barracks ok=no fail=none"); // under way until the layer ends it
        };
        var run = home.Autopilot(options);
        var left = new HashSet<IStationRun>();
        home.Run(
            run,
            _ => left.Count >= failures && home.Lines.Count(l => l.StartsWith("survival: travel: leave: losing-race: ", StringComparison.Ordinal) && l.Contains("she goes home", StringComparison.Ordinal)) >= failures,
            perFrame: a =>
            {
                if (a is { State: AutopilotState.Travel, CurrentRun: { Name: RungChangeStation.StationName } under } && left.Add(under))
                {
                    a.RaceLeaveForTest(home.Trip.View, "the race is lost at health 40/100: scripted");
                }
            });
        return (home, run, Armory);
    }

    /// <summary>A death on the rung change out is a death on the ground it was taking her to: <c>JourneyFacts.RouteOut</c> names it, and the death's count sets it aside.</summary>
    [Fact]
    public void A_death_on_the_trip_out_sets_the_ground_it_was_taking_her_to_aside()
    {
        var options = Options(null);
        var home = new ApWorld(Armory, output);
        JourneyContext? context = null;
        home.Prime = c => context = c;
        home.Factory.Script = spec =>
        {
            if (spec.Kind != StationKinds.RungChange)
            {
                return null;
            }

            context!.Facts.RouteOut = (Armory, "by-facility-hub-barracks"); // the plan out the rung change makes before its legs run
            return new ScriptedRun(spec.Name, _ => null, () => $"ground={Armory} route=by-facility-hub-barracks ok=no fail=none"); // under way until she dies
        };
        var run = home.Autopilot(options);
        var died = false;
        home.Run(
            run,
            _ => died && options.ApproachHolds.GivenUpOf(Armory) is not null,
            perFrame: a =>
            {
                if (!died && a is { State: AutopilotState.Travel, CurrentRun: { Name: RungChangeStation.StationName } })
                {
                    died = true;
                    home.Trip.Vendor.H.R.Bus.Publish(new PlayerDied("You have been slain by a scripted blow!", 0, DeathNoticeSource.VictimNotification));
                }
            });

        var holds = options.ApproachHolds;
        Assert.True(died);
        Assert.Equal((GroundFailure.Death, 45), (holds.KindOf(Armory), holds.MinutesLeft(Armory)));
        Assert.Single(home.Lines, l => l.StartsWith($"ladder: calibration miss: ground={Armory} ", StringComparison.Ordinal) && l.Contains(" kind=death: ", StringComparison.Ordinal));
    }

    [Fact]
    public void A_race_lost_on_a_trip_out_whose_route_is_not_known_is_a_loud_todo_and_sets_no_ground_aside()
    {
        var options = Options(null);
        var home = new ApWorld(Armory, output);
        home.Factory.Script = spec => spec.Kind != StationKinds.RungChange ? null : new ScriptedRun(spec.Name, _ => null, () => "ok=no fail=none"); // no plan out was made, so the facts name no route
        var run = home.Autopilot(options);
        var left = false;
        home.Run(
            run,
            _ => left,
            perFrame: a =>
            {
                if (!left && a is { State: AutopilotState.Travel, CurrentRun: { Name: RungChangeStation.StationName } })
                {
                    a.RaceLeaveForTest(home.Trip.View, "the race is lost at health 40/100: scripted");
                    left = true;
                }
            });

        Assert.True(left);
        Assert.Single(home.Lines, l => l.StartsWith(AutopilotScenario.RaceLostUnknownTodo + ": survival: the race is lost on a rung change out whose route is not known", StringComparison.Ordinal));
        Assert.Null(options.ApproachHolds.GivenUpOf(Armory));
    }

    [Theory]
    [MemberData(nameof(AllKinds))]
    public void Each_way_a_ground_fails_her_sets_it_aside_at_the_first_for_one_buff_cycle_with_one_calibration_miss(GroundFailure kind)
    {
        var options = Options(null);
        var (w, _, ground) = Drive(kind, options);
        var holds = options.ApproachHolds;

        Assert.NotNull(holds.GivenUpOf(ground)); // at the first failure: no count, no second try
        Assert.Equal(kind, holds.KindOf(ground));
        Assert.Equal(45, holds.MinutesLeft(ground));
        Assert.True(holds.IsHeld(ground)); // the ladder's next way out holds it by name
        var miss = Assert.Single(w.Lines, l => l.StartsWith($"ladder: calibration miss: ground={ground} level=", StringComparison.Ordinal));
        Assert.Contains($" kind={kind.Token()}: the rating's verdict for it was ", miss, StringComparison.Ordinal);
        Assert.Contains("; what happened: ", miss, StringComparison.Ordinal);
        Assert.DoesNotContain(w.Lines, l => l.Contains("autopilot recovery", StringComparison.Ordinal) && l.Contains("once more", StringComparison.Ordinal)); // no "tried once more"

        // it comes back only when the buff cycle has passed: standing a minute short of it (the give-up was at most a minute ago: 45 minutes left), handed back once at it
        var now = holds.Clock();
        holds.Clock = () => now + SetAsides.CycleSeconds - 60;
        Assert.True(holds.IsHeld(ground));
        Assert.Empty(holds.TakeBack());
        holds.Clock = () => now + SetAsides.CycleSeconds;
        Assert.False(holds.IsHeld(ground));
        var back = Assert.Single(holds.TakeBack());
        Assert.Equal((ground, kind), (back.Ground, back.Kind));
        Assert.Empty(holds.TakeBack());
    }

    [Theory]
    [MemberData(nameof(AllKinds))]
    public void An_orders_hunt_on_the_ground_ends_failed_by_name_at_the_first_whatever_the_kind_and_the_miss_is_not_logged(GroundFailure kind)
    {
        var ground = kind is GroundFailure.FightRetreat or GroundFailure.Death ? Ground : Armory;
        var lease = new HuntLease("o1", ground, new HuntUntil(HuntUntilKind.Kills, 500), DateTimeOffset.UnixEpoch);
        var options = Options(lease);
        var (w, _, _) = Drive(kind, options);

        Assert.NotNull(options.ApproachHolds.GivenUpOf(ground));
        if (kind == GroundFailure.Death)
        {
            Assert.Equal($"failed:hunt:{ground}:death", lease.Outcome); // a death ends the lease at once, on any ground (LeaseDeath)
        }
        else
        {
            Assert.Equal($"failed:hunt:{ground}:{kind.Token()}", lease.EndAsked); // asked at once; made at the next lull or the known state
        }

        Assert.DoesNotContain(w.Lines, l => l.StartsWith("ladder: calibration miss:", StringComparison.Ordinal)); // an order's ground is the owner's choice, not the ladder's
    }

    private static string OrderedGroundOf(GroundFailure kind) => kind is GroundFailure.FightRetreat or GroundFailure.Death ? Ground : Armory;

    /// <summary>An order's lease on <paramref name="ground"/> that asked for <paramref name="tries"/> tries.</summary>
    private static HuntLease OrderWithTries(string ground, int tries) => new("o1", ground, new HuntUntil(HuntUntilKind.Kills, 500), DateTimeOffset.UnixEpoch, null, tries);

    [Theory]
    [MemberData(nameof(AllKinds))]
    public void An_order_with_tries_goes_on_after_each_failure_before_its_last_while_the_ladder_still_holds_the_ground(GroundFailure kind)
    {
        var ground = OrderedGroundOf(kind);
        var lease = OrderWithTries(ground, 3);
        var options = Options(lease);
        var (w, _, _) = Drive(kind, options, failures: 2);

        Assert.Equal((2, 1, true), (lease.FailedTries, lease.TriesLeft, lease.Retrying)); // two of its three tries are lost, whatever the kind
        Assert.True(lease.Steers);
        Assert.Null(lease.EndAsked); // no end is asked, and a death ends nothing either
        Assert.Null(lease.Outcome);
        Assert.Equal([$"autopilot order: o1 hunt {ground}: try 1 of 3 failed ({kind.Token()})", $"autopilot order: o1 hunt {ground}: try 2 of 3 failed ({kind.Token()})"], w.Lines.Where(l => l.Contains(" failed (", StringComparison.Ordinal) && l.StartsWith("autopilot order: o1 ", StringComparison.Ordinal)));
        Assert.DoesNotContain(w.Lines, l => l.Contains("is asked: the ground failed her", StringComparison.Ordinal));
        Assert.Single(w.Lines, l => l.StartsWith($"autopilot order: o1 hunt {ground}: 2 of 3 tries are left after the failure (", StringComparison.Ordinal));
        Assert.Single(w.Lines, l => l.StartsWith($"autopilot order: o1 hunt {ground}: 1 of 3 tries are left after the failure (", StringComparison.Ordinal));

        // the set-aside stands for everything that is not the order: the ladder's next way out reads the ground held, and the order's lease is the process's, not the holds'
        Assert.NotNull(options.ApproachHolds.GivenUpOf(ground));
        Assert.True(options.ApproachHolds.IsHeld(ground));
        Assert.Equal(kind, options.ApproachHolds.KindOf(ground)); // the first kind stands
        Assert.Same(lease, options.Leases.Current);
    }

    [Theory]
    [MemberData(nameof(AllKinds))]
    public void An_order_with_tries_ends_failed_by_name_at_the_failure_that_is_its_last(GroundFailure kind)
    {
        var ground = OrderedGroundOf(kind);
        var lease = OrderWithTries(ground, 3);
        var options = Options(lease);
        var (w, _, _) = Drive(kind, options, failures: 3);

        Assert.Equal(3, lease.FailedTries);
        Assert.Equal(["1", "2", "3"], w.Lines.Where(l => l.StartsWith($"autopilot order: o1 hunt {ground}: try ", StringComparison.Ordinal)).Select(l => l[$"autopilot order: o1 hunt {ground}: try ".Length..][..1]));
        var end = $"failed:hunt:{ground}:{kind.Token()}";
        if (kind == GroundFailure.Death)
        {
            Assert.Equal((LeasePhase.Ended, end), (lease.Phase, lease.Outcome)); // a death ends the lease at once, as it always did
            Assert.EndsWith(" (try 3 of 3)", lease.OutcomeDetail, StringComparison.Ordinal);
        }
        else
        {
            Assert.Equal(end, lease.EndAsked);
            Assert.EndsWith(" (try 3 of 3)", lease.EndAskedWhy, StringComparison.Ordinal);
            Assert.Contains(w.Lines, l => l.StartsWith($"autopilot order: o1 hunt {ground}: {end} is asked: ", StringComparison.Ordinal) && l.Contains("there is no second try", StringComparison.Ordinal));
        }

        Assert.NotNull(options.ApproachHolds.GivenUpOf(ground));
    }

    /// <summary>The story the run told, oldest first.</summary>
    private static List<string> Told(AutopilotScenario autopilot) => [.. Enumerable.Range(0, autopilot.Story.Count).Select(i => autopilot.Story.Back(i).Text).Reverse()];

    [Fact]
    public void The_hud_says_a_try_lost_in_the_orders_words_and_not_that_the_ground_is_tried_again_in_45_minutes_while_one_try_keeps_the_old_sentence()
    {
        var what = "the hunt at " + Lifestone.Client.Session.Grounds.GroundCatalog.Get(Ground).Name;
        var (w, autopilot, _) = Drive(GroundFailure.FightRetreat, Options(OrderWithTries(Ground, 3)), failures: 2);
        w.Run(autopilot, frames: 8); // the set-aside's news is told at the next tick
        var told = Told(autopilot);

        Assert.Contains(AutopilotPlain.OrderTryFailed(what, 1, 3), told);
        Assert.Contains(AutopilotPlain.OrderTryFailed(what, 2, 3), told);
        Assert.DoesNotContain(told, s => s.StartsWith("Could not finish ", StringComparison.Ordinal) && s.Contains("Trying again in ", StringComparison.Ordinal)); // the order goes back at once: that would be untrue of it
        Assert.All(told, s => Assert.True(AutopilotPlain.Jargon(s) is null, $"jargon in: {s}"));

        var (w1, one, _) = Drive(GroundFailure.FightRetreat, Options(OrderWithTries(Ground, 1)), failures: 1);
        w1.Run(one, frames: 8);
        Assert.Contains(AutopilotPlain.SetAsideFor(what, 45), Told(one)); // an order with one try is as the ladder's own choice: set aside, tried again in a buff cycle
        Assert.DoesNotContain(Told(one), s => s.StartsWith("Could not finish ", StringComparison.Ordinal) && s.Contains("tries you asked", StringComparison.Ordinal));

        var (w3, three, _) = Drive(GroundFailure.FightRetreat, Options(OrderWithTries(Ground, 3)), failures: 3);
        w3.Run(three, frames: 8);
        Assert.Contains(AutopilotPlain.OrderTriesUsed(what, 3, 45), Told(three)); // the last try lost: she hunts elsewhere and the ladder weighs it again after the set-aside
    }

    [Fact]
    public void Her_own_switch_by_the_rating_that_fails_her_ends_failed_and_logs_the_miss_with_the_rating_s_numbers()
    {
        var facts = new RatedSwitchFacts("tusker-quarters", "Tusker Quarters", 1_200_000, Ground, "Temple", 1_900_000, 0.58, false, 3);
        var lease = new HuntLease("rating-3-1", Ground, new HuntUntil(HuntUntilKind.Rating, 0) { Rated = facts }, DateTimeOffset.UnixEpoch);
        var options = Options(lease);
        var (w, _, _) = Drive(GroundFailure.FightRetreat, options);

        Assert.Equal($"failed:hunt:{Ground}:fight-retreat", lease.EndAsked);
        var miss = Assert.Single(w.Lines, l => l.StartsWith($"ladder: calibration miss: ground={Ground} level=", StringComparison.Ordinal));
        Assert.Contains("the rating's verdict for it was her own switch by the rating: buff_cycle=3 from=tusker-quarters from_xp_h=1200000 to=" + Ground + " to_xp_h=1900000 gain=+58% survives=yes (death bar 0.01, rated strict)", miss, StringComparison.Ordinal);
    }

    /// <summary>A ground the rating did not send her to but kept her on: the miss names what its last pick said of it.</summary>
    [Fact]
    public void A_ground_the_last_pick_kept_her_on_logs_the_miss_with_that_picks_numbers()
    {
        var options = Options(null);
        var row = new RatedGround(Ground, "Temple", 1_050_858, 40, true, false, "best spot held");
        options.FirstPick.Picked(GroundPickRule.Decide(RatingPlayMode.On, Ground, [row], settingOff: true, toldToSwitch: false) with { Cycle = 2 });
        var (w, _, _) = Drive(GroundFailure.FightRetreat, options);

        var miss = Assert.Single(w.Lines, l => l.StartsWith($"ladder: calibration miss: ground={Ground} level=", StringComparison.Ordinal));
        Assert.Contains("the rating's last pick weighed it: buff_cycle=2 xp_h=1050858 survives=yes: best spot held", miss, StringComparison.Ordinal);
    }

    /// <summary>A walk that gave up wrote its give-up first: the failure that ends the station finds it standing, keeps its kind and reason, and the miss is logged once.</summary>
    [Fact]
    public void A_ground_the_walk_gave_up_keeps_its_first_kind_when_the_trip_out_then_retreats()
    {
        var options = Options(null);
        var (w, _, ground) = Drive(GroundFailure.WalkGaveUp, options);

        Assert.StartsWith("she will not reach the portal above the reserve", options.ApproachHolds.GivenUpOf(ground), StringComparison.Ordinal); // the leg's reason stands over the station's name
        Assert.Equal(GroundFailure.WalkGaveUp, options.ApproachHolds.KindOf(ground));
        Assert.Single(w.Lines, l => l.StartsWith("ladder: calibration miss:", StringComparison.Ordinal));
    }

    [Fact]
    public void The_miss_of_a_set_aside_is_taken_once_and_again_for_the_next_one()
    {
        var now = 100.0;
        var holds = new ApproachHolds { Clock = () => now };
        holds.GiveUp(Ground, "the first", kind: GroundFailure.Death);
        holds.GiveUp(Ground, "a second failure while it stands", kind: GroundFailure.FightRetreat); // the first reason and kind stand
        Assert.Equal((GroundFailure.Death, "the first"), holds.TakeMiss(Ground));
        Assert.Null(holds.TakeMiss(Ground)); // once

        now += SetAsides.CycleSeconds;
        Assert.Null(holds.TakeMiss(Ground)); // lapsed: nothing to note
        Assert.Single(holds.TakeBack());
        holds.GiveUp(Ground, "the next", kind: GroundFailure.FightRetreat);
        Assert.Equal((GroundFailure.FightRetreat, "the next"), holds.TakeMiss(Ground)); // the next set-aside has its own
    }

    /// <summary>A death's give-up stands for the ladder and the way out, but not against the trip for the body she left there.</summary>
    [Fact]
    public void A_death_s_set_aside_does_not_hold_the_trip_for_her_body()
    {
        var holds = new ApproachHolds { Clock = () => 0 };
        holds.GiveUp(Ground, "she died there", kind: GroundFailure.Death);
        Assert.NotNull(holds.GivenUpOf(Ground));
        Assert.Null(holds.GivenUpOfBeforeCorpse(Ground));

        holds.TakeBack();
        var other = new ApproachHolds { Clock = () => 0 };
        other.GiveUp(Ground, "a lost race", kind: GroundFailure.LostRace);
        Assert.Equal("a lost race", other.GivenUpOfBeforeCorpse(Ground)); // any other failure holds the corpse trip as before
    }

    [Theory]
    [InlineData(GroundFailure.FightRetreat, "fight-retreat", true)]
    [InlineData(GroundFailure.SurvivalLeave, "survival-leave", true)]
    [InlineData(GroundFailure.Death, "death", true)]
    [InlineData(GroundFailure.TripOutRetreat, "trip-out-retreat", false)]
    [InlineData(GroundFailure.LostRace, "lost-race", false)]
    [InlineData(GroundFailure.WalkGaveUp, "walk-gave-up", false)]
    public void Each_kind_has_its_token_and_the_player_s_sentence_names_the_hunt_or_the_way(GroundFailure kind, string token, bool onTheGround)
    {
        Assert.Equal((token, onTheGround), (kind.Token(), kind.OnTheGround()));
        var what = onTheGround ? "the hunt at Tusker Armory" : "the way to Tusker Armory";
        foreach (var text in (string[])[AutopilotPlain.SetAsideFor(what, 45), AutopilotPlain.TryingAgain(what)])
        {
            Assert.True(AutopilotPlain.Jargon(text) is null, $"jargon in: {text}");
        }

        Assert.Equal($"Could not finish {what}. Trying again in 45 minutes.", AutopilotPlain.SetAsideFor(what, 45));
    }
}

using System.Globalization;
using System.Numerics;
using Lifestone.Client.Movement;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Lifestone.Client.World;
using Lifestone.Data.World;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// docs/session.md section 151: the portal's answers (<c>m6-hop-iteleported</c>, <c>m6-hop-moved-before-use</c>) and the race lost on a route (<c>m6-race-lost-route</c>), over the rung rig scripted as the sprint's live logs were.
/// <list type="bullet">
/// <item>run 8, 2026-11-20 18:35:55.430 UTC: ACE's ITeleported (0x003C) came 16 ms before the teleport message; the hop read it as no teleport and sent a second Use.</item>
/// <item>run 8, 18:59:08.288: 0x04A7 (teleported too recently), the walk's touch took her 101 ms later, the hop paused 4 s and walked again: 6.8 s.</item>
/// <item>run 6, 2026-11-19 22:13:40.033: the seek's check read no teleport, the touch came 12 ms later, and the Use went out from the Network's room; the stall then read 46,478.6 m.</item>
/// <item>run 10, 2026-11-21 09:02:21, 09:14:23, 09:24:50: three races lost on the Holding's approach by the same route.</item>
/// </list>
/// </summary>
public sealed class PortalAnswerTests
{
    private static readonly TravelRoutes Routes = TravelRoutes.Default;

    private static readonly (uint Cell, Vector3 At) NetworkDrop = (0x00070133, new Vector3(60f, -70f, 0.005f));

    private static HuntingGround Burrow => GroundCatalog.Get("tusker-burrow");

    private static string Hex(uint guid) => guid.ToString("X8", CultureInfo.InvariantCulture);

    private static (RungRig Rig, TravelEdge Edge, PortalHopLeg Leg) Hop(string key = "network-to-refuge")
    {
        var t = new RungRig(51, at: NetworkDrop);
        t.Portals(Routes, key);
        var edge = Routes.Edge(key);
        return (t, edge, new PortalHopLeg(t.ContextWithBody(Burrow), RungPortal.Of(edge, Routes), "the test's rung change"));
    }

    // ------------------------------------------------------------------------------------------------ m6-hop-iteleported

    /// <summary>ITeleported before the teleport message is the Use taken: the arrival is waited for, one Use, no recovery (master: the wait ended on the 0x003C, a second Use).</summary>
    [Fact]
    public void ITeleported_before_the_teleport_is_the_Use_taken_with_no_second_Use()
    {
        var (t, edge, leg) = Hop();
        t.NoticeFirst[edge.Guid] = 0.5;

        var (_, status) = t.RunHop(leg);

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", t.R.H.Log.Lines.TakeLast(12)));
        Assert.Equal(1, t.Events.Count(e => e == "use:" + Hex(edge.Guid)));
        Assert.Equal(0, leg.Outcome.Recoveries);
        Assert.Single(t.Lines("hop network-to-refuge: check after the Use: ACE answered ITeleported (WeenieError 0x003C)"));
        Assert.Empty(t.Lines("recovery=use-again"));
        Assert.Empty(t.Lines("no teleport after the Use"));
        Assert.Single(t.Lines("hop:network-to-refuge: check after: present in cell 0xF682"));
    }

    /// <summary>
    /// 0x04A7 and then the walk's touch: the pause ends at the teleport and the next attempt reads it as the portal's touch, so no second Use is sent and the recovery line says the wait it had (master: a 4 s pause, the touch lost under a new
    /// mark, a second walk and Use).
    /// </summary>
    [Fact]
    public void A_too_recent_refusal_the_walks_touch_follows_is_the_hop_taken_with_no_second_Use()
    {
        var (t, edge, leg) = Hop();
        t.TooRecentThenTouch.Add(edge.Guid);

        var (_, status) = t.RunHop(leg);

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", t.R.H.Log.Lines.TakeLast(12)));
        Assert.Equal(1, t.Events.Count(e => e == "use:" + Hex(edge.Guid)));
        Assert.True(leg.Outcome.Taken);
        var again = Assert.Single(t.Lines("hop network-to-refuge: recovery=use-again: no teleport "));
        Assert.Contains("the server's answer", again, StringComparison.Ordinal);
        Assert.Contains("then a teleport", again, StringComparison.Ordinal);
        Assert.DoesNotContain("15", again, StringComparison.Ordinal);
        Assert.Single(t.Lines("hop network-to-refuge: Town Network: Oolutanga's Refuge took the player on touch during the walk (taken=touch)"));
        Assert.Single(t.Lines("hop:network-to-refuge: check after: present in cell 0xF682"));
    }

    /// <summary>A Use the server never answers: the recovery line says its real wait, the 15 s bound (master: "no teleport 15 s after the Use" for every wait, whatever ended it).</summary>
    [Fact]
    public void The_use_again_line_says_the_wait_it_had()
    {
        var (t, edge, leg) = Hop();
        t.Silent.Add(edge.Guid);

        var (_, status) = t.RunHop(leg);

        Assert.Equal(ScenarioStatus.Failed, status);
        var again = Assert.Single(t.Lines("hop network-to-refuge: recovery=use-again: no teleport "));
        Assert.Contains("no teleport 15.0 s after the Use (the 15 s bound, with no answer)", again, StringComparison.Ordinal);
        Assert.Contains(t.Lines("no teleport after the Use (attempt 1;"), l => l.Contains("the wait ended 15.0 s after the Use: the 15 s bound, with no answer", StringComparison.Ordinal));
    }

    /// <summary>
    /// The quest refusal (0x0474) is never answered by a second Use: the hop fails <c>quest-gate:&lt;key&gt;</c> after one (live sprint m6r5, 2026-12-06 18:10:20 UTC: two Uses of the Blackmire Temple portal, both refused, then
    /// <c>hop:facility-hub-to-blackmire:no-teleport</c>).
    /// </summary>
    [Fact]
    public void A_quest_refusal_fails_the_hop_by_its_name_after_one_Use()
    {
        const string Key = "facility-hub-to-blackmire";
        var t = new RungRig(51, at: HubDrop);
        t.Portals(Routes, Key);
        var edge = Routes.Edge(Key);
        t.QuestRefused.Add(edge.Guid);
        var leg = new PortalHopLeg(t.ContextWithBody(Burrow), RungPortal.Of(edge, Routes), "the test's errand");

        var (_, status) = t.RunHop(leg);

        Assert.Equal(ScenarioStatus.Failed, status);
        Assert.Equal(TownNetworkTrip.QuestGatePrefix + Key, leg.FailureName);
        Assert.Equal(1, t.Events.Count(e => e == "use:" + Hex(edge.Guid)));
        Assert.Empty(t.Lines("recovery=use-again"));
        Assert.Contains("the portal asks the quest fachubblackmireportal_flag and she does not hold it", leg.Failure, StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------------------------------------ m6-hop-moved-before-use

    /// <summary>
    /// The portal takes her after the seek's check and while the stance changes: the check before the Use reads the teleport, no Use is sent from the destination, and no distance across two landblocks is read (master: the Use from the
    /// destination's room, its stall read on the two landblocks' coordinates).
    /// </summary>
    [Fact]
    public void A_teleport_between_the_seeks_check_and_the_Use_sends_no_Use()
    {
        var (t, edge, leg) = Hop();
        t.R.CombatModeIs(8); // the magic mode: the peace before the Use waits for the server's answer, as live (run 6: 1.05 s)
        t.Travel.TeleportAfterArrival = r => r.Purpose == TravelPurpose.Seek ? (edge.DestCell, edge.DestOrigin, 0.01) : null;

        var (_, status) = t.RunHop(leg);

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", t.R.H.Log.Lines.TakeLast(12)));
        Assert.DoesNotContain("use:" + Hex(edge.Guid), t.Events);
        Assert.Contains("mode:1", t.Events);
        Assert.True(leg.Outcome.Taken);
        Assert.Single(t.Lines("hop network-to-refuge: check before the Use: a teleport began after the seek's check"));
        Assert.Empty(t.Lines("brought her no nearer"));
        Assert.Single(t.Lines("hop:network-to-refuge: check after: present in cell 0xF682"));
    }

    // ------------------------------------------------------------------------------------------------ m6-hop-own-portal-named

    private static readonly (uint Cell, Vector3 At) HubDrop = (0x8A020212, new Vector3(58.6391f, -89.9231f, 6.005f));

    /// <summary>Sprint run 6's failure at 2026-11-20 00:18:41.618 UTC, word for word but the own portal's words (<see cref="NavRunner.OwnPortalPassWords"/>), which the runner now adds: the dats' numbers (HubPortalKeepOffDatTests).</summary>
    private const string LiveRefusal = "travel:run:indoor-start-unreachable:0x8A020212: run 'journey-cell-21' to 0x8A020000 [71.73 -51.28 -12.05] in cell 0x8A02011A plan 1 rung 0: no path: portal-keep-off:Facility_Hub:_Tusker_Barracks: no way round it: "
        + "indoor-start-unreachable:0x8A020212: no room route from the start reaches a door with a lane outside; TODO(m6-room-way-out): the travel file names no way out of 0x8A020212 with the list, and the plan without the list passes "
        + "within the clearance on leg 111 (3.14 m); it passes 2.18 m from its own portal Facility_Hub:_Tusker_Cave, inside its reach (2.84 m); player in cell 0x8A020212 at (58.64, -89.92, 6.01)";

    /// <summary>
    /// The walk to the approach side refused by a keep-off that names another portal first and its own after: the hop's recovery for its own portal walks the facing side once and the hop goes on (master: the failure named the Barracks
    /// only, the recovery read no own portal, and the hop failed <c>hub-cave:portal-keep-off</c>).
    /// </summary>
    [Fact]
    public void A_front_walk_refused_with_its_own_portal_named_second_walks_the_facing_side_once()
    {
        var t = new RungRig(20, at: HubDrop);
        t.Portals(Routes, "hub-cave");
        var edge = Routes.Edge("hub-cave");
        var leg = new PortalHopLeg(t.ContextWithBody(Burrow), RungPortal.Of(edge, Routes), "the test's rung change");
        var refusals = 0;
        t.Travel.Refuse = r => r.Destination.Name == "hub-cave-front" && refusals++ == 0 ? LiveRefusal : null;

        var (_, status) = t.RunHop(leg);

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", t.R.H.Log.Lines.TakeLast(12)));
        Assert.Single(t.Lines("hop hub-cave: front point 0x8A02011A (71.7, -51.3) front=approach why=facing-past-portal"));
        Assert.Single(t.Lines("hop hub-cave: front point "), l => l.Contains("front=facing recovery=front-own-portal: the walk to the approach side would pass through Facility Hub: Tusker Cave", StringComparison.Ordinal));
        Assert.Equal(2, t.Travel.Requests.Count(r => r.Destination.Name == "hub-cave-front"));
        Assert.Contains("use:" + Hex(edge.Guid), t.Events);
        Assert.Equal(edge.DestCell >> 16, t.Landblock);
    }

    // ------------------------------------------------------------------------------------------------ m6-hop-walk-ended

    /// <summary>
    /// The climb's Tusker Abode hop (2026-11-26 00:34:11 to 00:34:28 UTC, docs/session.md section 151.6): ACE's walk to the portal brought her no nearer for 3 s and the hop said it stopped it, but nothing ended the client's MoveTo,
    /// and the seek yielded to it for 7.6 s until the 15 s rule cancelled it. The hop now ends the walk with a key and reads it ended before the seek. <c>walking</c>: the key ends it, then the seek and the second Use. <c>ended</c>: the
    /// controller's own rule ended it first, so no key. <c>held</c>: the key ends nothing, and the hop fails by name with no seek. The server's reports leave her 27 m out until the seek, as the climb's hand-over did.
    /// </summary>
    [Theory]
    [InlineData("walking")]
    [InlineData("ended")]
    [InlineData("held")]
    public void A_stalled_game_walk_is_ended_and_read_ended_before_her_own_steering_seeks(string walk)
    {
        var t = new RungRig(20, at: HubDrop);
        t.Portals(Routes, "hub-abode");
        var edge = Routes.Edge("hub-abode");
        var leg = new PortalHopLeg(t.ContextWithBody(Burrow), RungPortal.Of(edge, Routes), "the test's rung change");
        var keys = new GameWalkKeys(t, edge.Guid) { EndedBefore = walk == "ended", EndsNothing = walk == "held" };
        t.R.Api.Move.Bind(keys, false);
        t.Silent.Add(edge.Guid);
        var seeks = 0;
        t.Travel.EchoAt = r =>
        {
            if (r.Purpose != TravelPurpose.Seek)
            {
                return null;
            }

            if (seeks++ == 0)
            {
                return (edge.Cell, edge.Origin + new Vector3(27f, 0f, 0f));
            }

            t.Silent.Remove(edge.Guid); // her own steering's Use is answered
            return null;
        };

        var (_, status) = t.RunHop(leg);

        var log = string.Join(" | ", t.R.H.Log.Lines.TakeLast(12));
        Assert.Single(t.Lines("hop hub-abode: the game's walk to Facility Hub: Tusker Abode brought her no nearer for 3 s"));
        var afterUse = t.Events.SkipWhile(e => e != "use:" + Hex(edge.Guid)).ToList();
        if (walk == "held")
        {
            Assert.Equal(ScenarioStatus.Failed, status);
            Assert.Contains("hub-abode:walk-not-ended", leg.FailureName ?? string.Empty, StringComparison.Ordinal);
            Assert.Single(t.Lines("hop hub-abode: the game's walk to Facility Hub: Tusker Abode is ended as a key ends it"));
            Assert.DoesNotContain("travel:Seek", afterUse); // no seek into a walk still under way
            return;
        }

        Assert.True(status == ScenarioStatus.Succeeded, log);
        Assert.Equal(edge.DestCell >> 16, t.Landblock);
        Assert.Equal(2, t.Events.Count(e => e == "use:" + Hex(edge.Guid)));
        if (walk == "ended")
        {
            Assert.Single(t.Lines("hop hub-abode: check before the stop: the game's walk to Facility Hub: Tusker Abode has already ended"));
            Assert.DoesNotContain(t.Events, e => e.StartsWith("key:", StringComparison.Ordinal));
            return;
        }

        Assert.Equal(["use:" + Hex(edge.Guid), "key:press", "key:release", "travel:Seek"], afterUse.Where(e => e.StartsWith("key:", StringComparison.Ordinal) || e.StartsWith("travel:", StringComparison.Ordinal) || e.StartsWith("use:", StringComparison.Ordinal)).Take(4));
        Assert.Single(t.Lines("hop hub-abode: check after the stop: the game's walk to Facility Hub: Tusker Abode ended (cancelled (0x0036 ActionCancelled))"));
        Assert.False(keys.ServerMoving); // the seek's runner has no MoveTo to yield to
    }

    /// <summary>The movement controller of <see cref="A_stalled_game_walk_is_ended_and_read_ended_before_her_own_steering_seeks"/>: ACE walks her from the portal's first Use until a key press ends the walk, as the controller ends it (0x36).</summary>
    private sealed class GameWalkKeys(RungRig rig, uint portal) : IPlayerMovementIntents
    {
        private bool _ended;

        /// <summary>The controller's own rule ended the walk before the hop's stall.</summary>
        public bool EndedBefore { get; init; }

        /// <summary>A key press ends nothing (the walk stays under way).</summary>
        public bool EndsNothing { get; init; }

        public CellFrame Position => rig.R.H.State.Self.Position ?? default;

        public bool OnGround => true;

        public bool? ServerMoving => !EndedBefore && !_ended && rig.Events.Contains("use:" + Hex(portal));

        public string? LastServerMoveToEnd => EndedBefore ? "stuck" : _ended ? "cancelled (0x0036 ActionCancelled)" : null;

        public void HandleCommand(uint command, bool start, float speed = 1f)
        {
            rig.Events.Add(start ? "key:press" : "key:release");
            _ended |= start && !EndsNothing && ServerMoving == true;
        }

        public void SetHoldRun(bool on)
        {
        }

        public void SetHoldSidestep(bool on)
        {
        }

        public void ToggleAutoRun()
        {
        }

        public void CommenceJump(double now)
        {
        }

        public void DoJump(double now)
        {
        }
    }

    // ------------------------------------------------------------------------------------------------ m6-race-lost-route

    private const string Holding = "tusker-holding";

    private static JourneyFacts UnderWay(string route)
    {
        var facts = new JourneyFacts { RouteOut = (Holding, route) };
        return facts;
    }

    /// <summary>The run 10 shape: the first race lost on the Barracks drop's route makes the next way out the Refuge's, and the rung change's own plan takes it (master: the same route again).</summary>
    [Fact]
    public void A_race_lost_on_a_route_sends_the_next_way_out_by_another_route()
    {
        var facts = UnderWay("by-facility-hub-barracks");
        var before = RungRoute.Decide(Input(facts), Routes);
        Assert.Equal("by-facility-hub-barracks", before.RouteKey);

        var decided = RaceLostRoute.Note(facts, Routes, 60, reportOnly: false, "lost: 'Reaper' 11.9/s");

        Assert.Equal(RaceLostOutcome.OtherRoute, decided.Outcome);
        Assert.Equal("by-refuge", decided.Next);
        Assert.Contains("by-facility-hub-barracks", facts.FailedRoutesOf(Holding));
        Assert.Equal("by-refuge", RungRoute.Decide(Input(facts), Routes).RouteKey);
        Assert.Null(facts.ApproachAbandonedOf(Holding));
        Assert.Collection(
            decided.Lines,
            l => Assert.StartsWith("race_lost_route: check before: the race is lost on route by-facility-hub-barracks of tusker-holding", l.Text, StringComparison.Ordinal),
            l => Assert.StartsWith("race_lost_route: act: route by-facility-hub-barracks of tusker-holding is remembered as lost for the run", l.Text, StringComparison.Ordinal),
            l => Assert.StartsWith("race_lost_route: check after: the next way out to tusker-holding at level 60 takes route by-refuge", l.Text, StringComparison.Ordinal));
    }

    /// <summary>A race lost on every admitted route gives the ground's crossing up for the run, which the ladder's way out reads (<c>approach-abandoned</c>): the rung stays where it was.</summary>
    [Fact]
    public void A_race_lost_on_every_route_gives_the_crossing_up_for_one_buff_cycle()
    {
        var facts = UnderWay("by-facility-hub-barracks");
        RaceLostRoute.Note(facts, Routes, 60, reportOnly: false, "the first");
        facts.RouteOut = (Holding, "by-refuge");

        var decided = RaceLostRoute.Note(facts, Routes, 60, reportOnly: false, "the second");

        Assert.Equal(RaceLostOutcome.GivenUp, decided.Outcome);
        Assert.StartsWith("the race was lost on every route of tusker-holding that admits level 60 (by-facility-hub-barracks, by-refuge) this run; the last on by-refuge: the second", facts.ApproachAbandonedOf(Holding), StringComparison.Ordinal);
        Assert.Contains(decided.Lines, l => l.Text.Contains("the crossing is given up for one buff cycle", StringComparison.Ordinal));
    }

    /// <summary>
    /// m6-race-lost-route, the named exception to report-only (the owner's ruling of 2026-11-22; sprint run 10 took the lost route again after each leave): under the settings file's <c>gates = ignore</c> a race lost on every admitted
    /// route gives the crossing up for the run all the same, by name, and marks it as the exception. One lost route of two is no exception: the next way out takes the other. Before the ruling the second loss left the crossing
    /// open (<c>ReportOnly</c>, no abandon), so this fails without it.
    /// </summary>
    [Fact]
    public void Under_report_only_a_race_lost_on_every_route_still_gives_the_crossing_up_as_the_named_exception()
    {
        var facts = UnderWay("by-facility-hub-barracks");
        var first = RaceLostRoute.Note(facts, Routes, 60, reportOnly: true, "the first");
        Assert.Equal(RaceLostOutcome.OtherRoute, first.Outcome); // one route lost: the exception does not fire, the next way out takes the Refuge's
        Assert.Null(facts.ApproachAbandonedOf(Holding));
        Assert.Null(facts.AbandonedOverReportOf(Holding));
        facts.RouteOut = (Holding, "by-refuge");

        var decided = RaceLostRoute.Note(facts, Routes, 60, reportOnly: true, "the second");

        Assert.Equal(RaceLostOutcome.GivenUpOverReport, decided.Outcome);
        Assert.Null(decided.Next);
        const string giveUp = "the race was lost on every route of tusker-holding that admits level 60 (by-facility-hub-barracks, by-refuge) this run; the last on by-refuge: the second";
        Assert.StartsWith(giveUp, facts.ApproachAbandonedOf(Holding), StringComparison.Ordinal);
        Assert.StartsWith(giveUp, facts.AbandonedOverReportOf(Holding), StringComparison.Ordinal);
        var after = Assert.Single(decided.Lines, l => l.Text.StartsWith("race_lost_route: check after: ", StringComparison.Ordinal));
        Assert.True(after.Warn);
        Assert.Contains("report only (the settings file's gates = ignore), but a race lost on every admitted route is its named exception", after.Text, StringComparison.Ordinal);
        Assert.Contains("the crossing to tusker-holding is given up for one buff cycle all the same, so the ladder's next way out holds it (approach-abandoned) and she hunts her current ground", after.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("TODO(", after.Text, StringComparison.Ordinal);
        Assert.Equal(2, facts.RaceLostOf(Holding).Count);
    }

    /// <summary>
    /// m6-race-lost-route, the way out's side of the exception (<c>AutopilotScenario.ReportOnlyHands</c>): under report-only an approach verdict is handed on as none, so no approach holds a ground, except a crossing given up over
    /// report-only (the facts' and the process's mark), which is handed on as it stands and holds by name (<c>approach-abandoned</c>); a crossing abandoned some other way (the crossing's measure, which never gives up under
    /// report-only) is not. With the approach checks holding, every verdict is handed on as before.
    /// </summary>
    [Fact]
    public void The_way_out_under_report_only_lets_only_the_race_lost_crossing_hold()
    {
        var facts = UnderWay("by-facility-hub-barracks");
        RaceLostRoute.Note(facts, Routes, 60, reportOnly: true, "the first");
        facts.RouteOut = (Holding, "by-refuge");
        RaceLostRoute.Note(facts, Routes, 60, reportOnly: true, "the second");
        var abandoned = new Lifestone.Client.Session.Vitals.ApproachVerdict(true, Holding, "survivable", null, []) { Abandoned = facts.ApproachAbandonedOf(Holding) };
        var holds = new ApproachHolds();
        holds.NoteAbandoned(Holding, facts.ApproachAbandonedOf(Holding)!, facts.ApproachAbandonedUntil(Holding));
        holds.NoteOverReport(Holding, facts.AbandonedOverReportOf(Holding)!);

        var handed = AutopilotScenario.ReportOnlyHands(abandoned, reportOnly: true, facts.AbandonedOverReportOf(Holding));
        Assert.Same(abandoned, handed);
        Assert.True(handed!.Holds);
        Assert.Equal("approach-abandoned", handed.Kind);
        Assert.Same(abandoned, AutopilotScenario.ReportOnlyHands(abandoned, reportOnly: true, holds.OverReportOf(Holding))); // a host restart's new facts: the process's mark stands

        var measured = abandoned with { Abandoned = "the crossing's measure" };
        Assert.Null(AutopilotScenario.ReportOnlyHands(measured, reportOnly: true, overReport: null)); // report-only as before
        var costly = new Lifestone.Client.Session.Vitals.ApproachVerdict(false, Holding, "not survivable", null, []);
        Assert.Null(AutopilotScenario.ReportOnlyHands(costly, reportOnly: true, facts.AbandonedOverReportOf(Holding))); // only an abandoned crossing is the exception
        Assert.Same(costly, AutopilotScenario.ReportOnlyHands(costly, reportOnly: false, overReport: null)); // the checks hold: as before
        Assert.Null(AutopilotScenario.ReportOnlyHands(null, reportOnly: true, facts.AbandonedOverReportOf(Holding)));
    }

    /// <summary>A lost race whose route is not known is a loud named TODO and nothing is remembered.</summary>
    [Fact]
    public void A_race_lost_with_no_route_under_way_is_a_loud_todo()
    {
        var facts = new JourneyFacts();

        var decided = RaceLostRoute.Note(facts, Routes, 60, reportOnly: false, "lost");

        Assert.Equal(RaceLostOutcome.Unknown, decided.Outcome);
        Assert.StartsWith(RaceLostRoute.UnknownTodo, Assert.Single(decided.Lines).Text, StringComparison.Ordinal);
        Assert.Empty(facts.FailedRoutesOf(Holding));
    }

    private const string Barracks = "tusker-barracks";

    /// <summary>Where she stood at the race lost on 2026-12-06 at 18:29:54 UTC: the fight-back's shot check at 18:29:46.857 (<c>from 0xF07F0039 [176.0 13.4 13.2]</c>), 2.5 m from the Barracks' entry portal.</summary>
    private static readonly CellPosition BarracksEntryFight = new(0xF07F0039, new Vector3(176.0f, 13.4f, 13.2f));

    private static JourneyFacts BarracksUnderWay() => new() { RouteOut = (Barracks, "by-facility-hub") };

    private static RungRouteInput BarracksInput(JourneyFacts facts) =>
        new(GroundCatalog.Get(Barracks), RungDirection.Out, RungWhere.Home, "holtburg", 52, KnowsLifestoneRecall: true, KnowsPortalRecall: false, KnowsPortalTie: false, PortalTie.Unknown, HoldsGem: false, FailedRoutes: facts.FailedRoutesOf(Barracks));

    /// <summary>
    /// Qwinnie's sprint (cache/m6/sprint/run-fresh-m6r5/one-window.log, 2026-12-06 18:29:54 UTC): the race was lost to White Phyntos Wasps 2.5 m from the Barracks' entry on the Facility Hub route, and master remembered the route as
    /// lost, so the next way out took the Refuge's: a 1,275 m run of 477 s, 12 fight-backs and 16 kills, ending at the same wasps (18:38:54). Both routes end at that entry, so the switch keeps no clear of it: the route is kept, and the
    /// rung change's own plan takes it again (master: <c>OtherRoute</c>, <c>by-refuge</c>).
    /// </summary>
    [Fact]
    public void The_1829_race_lost_at_the_Barracks_entry_keeps_the_Facility_Hub_route()
    {
        var facts = BarracksUnderWay();

        var decided = RaceLostRoute.Note(facts, Routes, 52, reportOnly: false, "lost: 'White Phyntos Wasp' 29.4/s", BarracksEntryFight);

        Assert.Equal(RaceLostOutcome.Kept, decided.Outcome);
        Assert.Equal("by-facility-hub", decided.Next);
        Assert.Empty(facts.FailedRoutesOf(Barracks));
        Assert.Empty(facts.RaceLostOf(Barracks));
        Assert.Equal(1, facts.RaceKeptOf(Barracks, "by-facility-hub"));
        Assert.Null(facts.ApproachAbandonedOf(Barracks));
        Assert.Equal("by-facility-hub", RungRoute.Decide(BarracksInput(facts), Routes).RouteKey);
        Assert.Collection(
            decided.Lines,
            l => Assert.StartsWith("race_lost_route: check before: the race is lost on route by-facility-hub of tusker-barracks (the rung change out under way) at 0xF07F0039 [176 13.4 13.2]", l.Text, StringComparison.Ordinal),
            l =>
            {
                Assert.StartsWith("race_lost_route: act: route by-facility-hub of tusker-barracks is kept, not remembered as lost (1 race(s) lost on it and kept this run): the race was lost 0.4 m from its path", l.Text, StringComparison.Ordinal);
                Assert.Contains("every other admitted route passes the same place within the 40 m reach (by-refuge 2.5 m): a switch keeps no clear of it", l.Text, StringComparison.Ordinal);
                Assert.Contains("so the travel file's order keeps it: by-facility-hub (197 m, 3 portal(s), 0 danger cell(s)) against by-refuge (1473 m, 2 portal(s), 12 danger cell(s))", l.Text, StringComparison.Ordinal);
            },
            l => Assert.Equal("race_lost_route: check after: the next way out to tusker-barracks at level 52 takes route by-facility-hub again", l.Text));
        Assert.Equal("Keeping the same way to Tusker Barracks: the other way passes the spot she fell back from too, and it is longer (1473 m against 197 m).", decided.Plain);
        Assert.Null(AutopilotPlain.Jargon(decided.Plain!));
    }

    /// <summary>A race lost on the kept route again at the same spot keeps it again: no route keeps clear of the entry, and the second retreat of a buff cycle is the set-aside's to answer (section 213.4), not the route's.</summary>
    [Fact]
    public void A_second_race_lost_at_the_same_entry_keeps_the_route_again()
    {
        var facts = BarracksUnderWay();
        RaceLostRoute.Note(facts, Routes, 52, reportOnly: false, "the first", BarracksEntryFight);

        var decided = RaceLostRoute.Note(facts, Routes, 52, reportOnly: false, "the second", BarracksEntryFight);

        Assert.Equal(RaceLostOutcome.Kept, decided.Outcome);
        Assert.Equal(2, facts.RaceKeptOf(Barracks, "by-facility-hub"));
        Assert.Equal("by-facility-hub", RungRoute.Decide(BarracksInput(facts), Routes).RouteKey);
    }

    /// <summary>
    /// A race lost where the other route never walks, inside the Facility Hub (the Barracks portal's own cell and point in the travel file), was lost on the route's own stretch: the route is lost and the next way out takes the Refuge's,
    /// as before the place was read.
    /// </summary>
    [Fact]
    public void A_race_lost_inside_the_Facility_Hub_still_sends_the_next_way_out_by_the_Refuge()
    {
        var facts = BarracksUnderWay();
        var hub = Routes.Edge("hub-barracks");

        var decided = RaceLostRoute.Note(facts, Routes, 52, reportOnly: false, "lost", new CellPosition(hub.Cell, hub.Origin));

        Assert.Equal(RaceLostOutcome.OtherRoute, decided.Outcome);
        Assert.Equal("by-refuge", decided.Next);
        Assert.Contains("by-facility-hub", facts.FailedRoutesOf(Barracks));
        Assert.Equal("by-refuge", RungRoute.Decide(BarracksInput(facts), Routes).RouteKey);
        var act = Assert.Single(decided.Lines, l => l.Text.StartsWith("race_lost_route: act: ", StringComparison.Ordinal));
        Assert.Contains("is remembered as lost for the run (lost: by-facility-hub): by-refuge keeps clear of where it was lost (never in its frame from its path, past the 40 m reach; by-facility-hub 0 m): the race was lost on by-facility-hub's own stretch", act.Text, StringComparison.Ordinal);
        Assert.Equal("Taking another way to Tusker Barracks next time: she had to fall back on this one.", decided.Plain);
        Assert.Null(AutopilotPlain.Jargon(decided.Plain!));
    }

    /// <summary>
    /// The prices the choice reads, from the travel file: the Facility Hub route's metres are its steps' walks and its run, three portals; the Refuge's two portals and a 1,276 m run that comes near the island's encounter cells. A
    /// table counts up to its highest level: the Burrow's Refuge route passes only the low tables (8 to 30), none at 52. The place of the 18:29:54 race lies within reach of both Barracks paths.
    /// </summary>
    [Fact]
    public void The_Barracks_routes_are_priced_from_the_travel_file()
    {
        var hubRoute = Routes.RoutesFor(Barracks).Single(r => r.Key == "by-facility-hub");
        var refugeRoute = Routes.RoutesFor(Barracks).Single(r => r.Key == "by-refuge");
        var hub = RoutePrice.Of(Routes, hubRoute, 52);
        var refuge = RoutePrice.Of(Routes, refugeRoute, 52);

        Assert.Equal(hubRoute.Steps.Sum(s => s.WalkMetres ?? 0) + hubRoute.Run!.Metres, hub.Metres, 6);
        Assert.Equal(refugeRoute.Steps.Sum(s => s.WalkMetres ?? 0) + refugeRoute.Run!.Metres, refuge.Metres, 6);
        Assert.Equal((3, 2), (hub.Hops, refuge.Hops));
        Assert.Equal(0, hub.DangerCells);
        Assert.True(refuge.DangerCells > 0, refuge.ToString());
        var burrowRefuge = Routes.RoutesFor(Burrow.Key).Single(r => r.Key == "by-refuge"); // near the low tables only (8 to 30)
        Assert.Equal(0, RoutePrice.Of(Routes, burrowRefuge, 52).DangerCells);
        Assert.True(RoutePrice.Of(Routes, burrowRefuge, 20).DangerCells > 0);
        Assert.False(hub.CheaperThan(refuge)); // one portal more: no route is cheaper on every count, and the travel file's order decides
        Assert.False(refuge.CheaperThan(hub));
        Assert.InRange(hub.NearestMetres(BarracksEntryFight.CellId, BarracksEntryFight.Local)!.Value, 0, RaceLostRoute.PlaceReachMetres);
        Assert.InRange(refuge.NearestMetres(BarracksEntryFight.CellId, BarracksEntryFight.Local)!.Value, 0, RaceLostRoute.PlaceReachMetres);
    }

    /// <summary>The rung change's plan out names its route for the run's facts (the survival layer's leave reads it); a plan home clears it.</summary>
    [Fact]
    public void The_rung_changes_plan_out_names_its_route_and_a_plan_home_clears_it()
    {
        var t = new RungRig(level: 10);
        t.Portals(Routes, "holtburg-to-network", "network-to-refuge");
        t.Entry(Burrow.Entry!, Burrow);
        var context = t.Context(Burrow);
        context.Facts.RouteOut = (Burrow.Key, "stale");

        t.RunStation(new RungChangeStation(RungDirection.Home), context); // from Holtburg: a plan home

        Assert.Null(context.Facts.RouteOut);
        t.RunStation(new RungChangeStation(), context);
        Assert.Equal((Burrow.Key, "by-refuge"), context.Facts.RouteOut);
    }

    private static RungRouteInput Input(JourneyFacts facts) =>
        new(GroundCatalog.Get(Holding), RungDirection.Out, RungWhere.Home, "holtburg", 60, KnowsLifestoneRecall: true, KnowsPortalRecall: false, KnowsPortalTie: false, PortalTie.Unknown, HoldsGem: false, FailedRoutes: facts.FailedRoutesOf(Holding));
}

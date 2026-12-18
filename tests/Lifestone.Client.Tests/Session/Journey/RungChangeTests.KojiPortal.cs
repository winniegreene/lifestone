using System.Numerics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// Koji's portals on the way out (docs/autopilot-rules.md, "Koji's portals"): the rung change asks the buff bot for the portal the ground's <c>way_in</c> names, walks in and plans again from where it put her; a refusal or no answer
/// gets one more ask, then the ground's own way. The rule lives in the rung change alone, so two callers prove it: the station as the autopilot's Travel state and a quest's way out start it (<c>new RungChangeStation()</c>), and the
/// journey's travel seam's rung change, which the ladder's hunt, an order and a trip take.
/// </summary>
public sealed partial class RungChangeTests
{
    private const string BurrowPortal = "the Tusker Burrow";

    private static HuntingGround KojiBurrow => Burrow with { WayIn = BuffBotPortalSide.Left };

    private static RungRig KojiRig(Func<int, BuffBotPortalSide, string?> answers, (uint Cell, Vector3 At)? drop = null)
    {
        var t = new RungRig(level: 10);
        t.Portals(Routes, "holtburg-to-network", "network-to-refuge");
        t.Entry(BurrowEntry, Burrow);
        t.PlaceKoji();
        t.KojiAnswers = answers;
        t.KojiDrop = drop ?? (Burrow.Arrival.Cell, Burrow.Arrival.Origin);
        return t;
    }

    private static JourneyContext KojiOn(RungRig t, HuntingGround ground)
    {
        var context = t.Context(ground);
        context.Facts.KojiPortals = true;
        return context;
    }

    private static string? Said(IStationRun run) => ((IStationSays)run).Said?.Text;

    [Fact]
    public void The_station_asks_Koji_for_the_ground_s_portal_walks_in_and_plans_nothing_more_from_the_ground()
    {
        var t = KojiRig((_, side) => BuffBotPortalWire.Up(BurrowPortal, side, 60));
        var (run, status) = t.RunStation(new RungChangeStation(), KojiOn(t, KojiBurrow));

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", t.R.H.Log.Lines.TakeLast(12)));
        Assert.Equal(["portal left"], t.KojiHeard);
        Assert.Contains("use:" + RungRig.GatewayGuid.ToString("X8", System.Globalization.CultureInfo.InvariantCulture), t.Events);
        Assert.DoesNotContain(t.Events, e => e == "use:" + Routes.Edge("holtburg-to-network").Guid.ToString("X8", System.Globalization.CultureInfo.InvariantCulture)); // no hop of the walk
        Assert.Equal(0x01D4u, t.Landblock);
        Assert.Contains(" route=here ", run.VerdictFields(), StringComparison.Ordinal); // planned again from the ground: nothing to walk
        Assert.EndsWith(" koji=taken", run.VerdictFields(), StringComparison.Ordinal);
        Assert.Single(t.Lines("koji_portal: ground=tusker-burrow side=left asks=1 result=taken cell=0x01D40100"));
        Assert.Equal(AutopilotPlain.KojiPortalTaken(BurrowPortal, KojiBurrow.Name), Said(run));
    }

    [Fact]
    public void A_refusal_gets_one_more_ask_and_a_portal_then_is_taken()
    {
        var t = KojiRig((n, side) => n == 1 ? BuffBotPortalWire.NoTie(BurrowPortal) : BuffBotPortalWire.Up(BurrowPortal, side, 60));
        var (run, status) = t.RunStation(new RungChangeStation(), KojiOn(t, KojiBurrow));

        Assert.Equal(ScenarioStatus.Succeeded, status);
        Assert.Equal(["portal left", "portal left"], t.KojiHeard);
        Assert.Single(t.Lines("koji_portal: recovery=ask-again: koji-portal:refused:no-tie"));
        Assert.EndsWith(" koji=taken", run.VerdictFields(), StringComparison.Ordinal);
        Assert.Equal(0x01D4u, t.Landblock);
    }

    [Theory]
    [InlineData(true, "koji=walk:refused:not-set", "he holds no portal that way")]
    [InlineData(false, "koji=walk:no-answer", "he did not answer")]
    public void No_portal_after_the_second_ask_and_she_walks_the_ground_s_own_way(bool refuses, string field, string words)
    {
        var t = KojiRig((_, side) => refuses ? BuffBotPortalWire.NotSet(side) : null);
        var (run, status) = t.RunStation(new RungChangeStation(), KojiOn(t, KojiBurrow));

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", t.R.H.Log.Lines.TakeLast(12)));
        Assert.Equal(2, t.KojiHeard.Count); // the ask and one recovery
        Assert.Contains(" route=by-refuge hops=3 ", run.VerdictFields(), StringComparison.Ordinal); // the plan she had: the hops of the walk
        Assert.EndsWith(" " + field, run.VerdictFields(), StringComparison.Ordinal);
        Assert.Single(t.Lines("koji_portal: ground=tusker-burrow side=left asks=2 result=" + field["koji=".Length..]));
        Assert.Contains(words, Said(run), StringComparison.Ordinal);
        Assert.Equal(0x01D4u, t.Landblock);
    }

    [Fact]
    public void An_arrival_where_the_way_does_not_go_on_is_named_and_the_way_is_planned_from_there()
    {
        var t = KojiRig((_, side) => BuffBotPortalWire.Up(BurrowPortal, side, 60), drop: (0x12340001u, new Vector3(10, 10, 0)));
        var (run, _) = t.RunStation(new RungChangeStation(), KojiOn(t, KojiBurrow));

        Assert.Contains(" koji=wrong-landblock", run.VerdictFields(), StringComparison.Ordinal);
        Assert.Single(t.Lines("koji_portal: koji-portal:wrong-landblock: check after: landblock 0x1234 is neither tusker-burrow's"));
        Assert.Equal(2, t.Lines("rung_change plan: ").Count); // the first plan, and the one from where his portal put her
        Assert.Single(t.KojiHeard); // never asked again from a place she cannot ask from
    }

    [Fact]
    public void Off_or_for_a_ground_that_names_no_portal_of_his_nothing_is_told_and_the_verdict_is_as_before()
    {
        var off = KojiRig((_, side) => BuffBotPortalWire.Up(BurrowPortal, side, 60));
        var (offRun, offStatus) = off.RunStation(new RungChangeStation(), off.Context(KojiBurrow));
        Assert.Equal(ScenarioStatus.Succeeded, offStatus);
        Assert.Empty(off.KojiHeard);
        Assert.DoesNotContain("koji=", offRun.VerdictFields(), StringComparison.Ordinal);
        Assert.Empty(off.Lines("koji_portal"));

        var none = KojiRig((_, side) => BuffBotPortalWire.Up(BurrowPortal, side, 60));
        var (noneRun, noneStatus) = none.RunStation(new RungChangeStation(), KojiOn(none, Burrow));
        Assert.Equal(ScenarioStatus.Succeeded, noneStatus);
        Assert.Empty(none.KojiHeard);
        Assert.EndsWith(" koji=no-way-in", noneRun.VerdictFields(), StringComparison.Ordinal);
    }

    [Fact]
    public void The_journey_s_travel_to_a_ground_asks_Koji_by_the_same_rule()
    {
        var t = KojiRig((_, side) => BuffBotPortalWire.Up(BurrowPortal, side, 60));
        var (travel, context) = t.Journey(KojiBurrow);
        context.Facts.KojiPortals = true;

        var leg = travel.GoTo(t.Session, new TravelRequest(KojiBurrow.ArrivalDestination(), TravelPurpose.Ground), t.Now);
        Assert.Equal(TravelStatus.Arrived, t.RunLeg(leg));
        Assert.Equal(["portal left"], t.KojiHeard);
        Assert.Single(t.Lines("koji_portal: ground=tusker-burrow side=left asks=1 result=taken"));
        Assert.Equal(0x01D4u, t.Landblock);
    }
}

using Lifestone.Client.Options;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The Facility Hub Portal Gem leg (<see cref="HubGemRule"/>, <c>--hub-gem</c>, on by default): the planner uses a held gem with its cooldown clear for the way to the hub when it costs less than the portals; a refused use falls back to the
/// portals' route. The rule lives in <see cref="RungRoute.Decide"/> alone, so two callers prove it: a way out (<c>new RungChangeStation()</c>) and the plan cut at the hub's place (the corpse trip's <c>stop_at</c>).
/// </summary>
public sealed partial class RungChangeTests
{
    private static TravelGem HubGem => Routes.ShortcutGems[0];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_next_walk_starts_as_soon_as_she_is_present_in_each_hub(bool gem)
    {
        var t = new RungRig(level: 15, hubGem: gem);
        t.Portals(Routes, "holtburg-to-network", "network-to-facility-hub", "hub-burrow");
        t.Entry(BurrowEntry, Burrow);
        var present = new Dictionary<uint, double>();
        var firstWalk = new Dictionary<uint, double>();
        t.Travel.WalkingOn = _ =>
        {
            Assert.Equal(SelfTravel.Present, t.R.H.State.Self.Travel);
            firstWalk.TryAdd(t.Landblock, t.Now);
            return false;
        };

        var (_, status) = t.RunStation(new RungChangeStation(), t.Context(Burrow), each: () =>
        {
            if (t.R.H.State.Self.Travel == SelfTravel.Present)
            {
                present.TryAdd(t.Landblock, t.Now);
            }
        });

        Assert.Equal(ScenarioStatus.Succeeded, status);
        var network = Routes.Edge("holtburg-to-network").DestCell >> 16;
        Assert.Equal(!gem, firstWalk.ContainsKey(network));
        if (!gem)
        {
            Assert.Equal(present[network], firstWalk[network]);
        }

        Assert.Equal(present[HubGem.DestLandblock], firstWalk[HubGem.DestLandblock]);
        var island = Routes.Edge("hub-burrow").DestCell >> 16;
        Assert.True(firstWalk[island] - present[island] >= 2);
    }

    private static RungRouteInput HubInput(string ground, int level, bool gem, string? stopAt = null, IReadOnlyList<DueTownStop>? due = null) =>
        new(GroundCatalog.Get(ground), RungDirection.Out, RungWhere.Home, "holtburg", level, false, false, true, PortalTie.Unknown, false, null, stopAt, ShortcutGem: gem ? HubGem : null, DueTownStops: due);

    private static readonly DueTownStop UzizDue = new("town-network", "Uziz", "Archmage Sammam al-Ashiz", ["Platinum Scarab"]);

    [Fact]
    public void The_hub_gem_is_planned_over_the_two_hops_when_it_costs_less_and_the_route_is_today_s_without_it()
    {
        var with = RungRoute.Decide(HubInput("tusker-holding", 61, gem: true), Routes);
        var without = RungRoute.Decide(HubInput("tusker-holding", 61, gem: false), Routes);

        Assert.Equal(["hop:holtburg-to-network", "hop:network-to-facility-hub"], Shape(without).Take(2));
        Assert.Equal("gem-use:" + HubGem.Key, Shape(with)[0]);
        Assert.Equal(Shape(without).Skip(2), Shape(with).Skip(1));
        Assert.Equal(without.RouteKey, with.RouteKey);
        var portals = LegCost.Of(without.Legs.Take(2));
        Assert.True(LegCost.GemSeconds < portals, $"{LegCost.GemSeconds} vs {portals}");
        Assert.Contains("hub gem: ", with.Why, StringComparison.Ordinal);
        Assert.Contains(portals.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s", with.Why, StringComparison.Ordinal);
        Assert.Contains((ushort)(HubGem.DestCell >> 16), Routes.PlaceOf("facility-hub")!.Landblocks);
    }

    [Fact]
    public void The_costs_are_the_measured_ones()
    {
        Assert.InRange(LegCost.Of(RungRoute.Decide(HubInput("tusker-holding", 61, gem: false), Routes).Legs.Take(2)), 28, 43); // under the live home-to-hub times (34, 43, 36 s): the first walk from where she stands is not in it
    }

    [Fact]
    public void The_gem_is_ready_only_when_the_option_is_on_it_is_held_and_its_cooldown_has_run_out()
    {
        Assert.True(HubGemRule.Ready(true, HubGem, true, 100, null));
        Assert.False(HubGemRule.Ready(false, HubGem, true, 100, null));
        Assert.False(HubGemRule.Ready(true, HubGem, false, 100, null));
        Assert.False(HubGemRule.Ready(true, HubGem, true, 100, 80)); // 20 s after a use of 30 s
        Assert.True(HubGemRule.Ready(true, HubGem, true, 110, 80));
        Assert.Equal(30, HubGem.CooldownSeconds);
    }

    [Fact]
    public void The_plan_cut_at_the_hub_s_place_ends_with_the_gem()
    {
        var cut = RungRoute.Decide(HubInput("tusker-burrow", 15, gem: true, stopAt: "facility-hub"), Routes);

        Assert.Equal(["gem-use:" + HubGem.Key], Shape(cut));
        Assert.Equal(["hop:holtburg-to-network", "hop:network-to-facility-hub"], Shape(RungRoute.Decide(HubInput("tusker-burrow", 15, gem: false, stopAt: "facility-hub"), Routes)));
    }

    [Fact]
    public void The_option_is_on_by_default_and_off_gives_the_portals()
    {
        Assert.True(AutopilotOptions.FromArguments(CommandLineArgument.ParseAll([])).HubGem);
        Assert.True(AutopilotOptions.FromArguments(CommandLineArgument.ParseAll(["--hub-gem=on"])).HubGem);
        Assert.False(AutopilotOptions.FromArguments(CommandLineArgument.ParseAll(["--hub-gem=off"])).HubGem);
    }

    [Fact]
    public void The_station_uses_the_held_hub_gem_by_default_and_the_portals_with_the_option_off()
    {
        var t = new RungRig(level: 15, hubGem: true);
        t.Portals(Routes, "holtburg-to-network", "network-to-facility-hub", "hub-burrow");
        t.Entry(BurrowEntry, Burrow);
        var (run, status) = t.RunStation(new RungChangeStation(), t.Context(Burrow));

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", t.R.H.Log.Lines.TakeLast(12)));
        Assert.Contains("use:" + RungRig.HubGemGuid.ToString("X8", System.Globalization.CultureInfo.InvariantCulture), t.Events);
        Assert.DoesNotContain("use:" + Routes.Edge("holtburg-to-network").Guid.ToString("X8", System.Globalization.CultureInfo.InvariantCulture), t.Events);
        Assert.DoesNotContain("use:" + Routes.Edge("network-to-facility-hub").Guid.ToString("X8", System.Globalization.CultureInfo.InvariantCulture), t.Events);
        Assert.Contains("use:" + Routes.Edge("hub-burrow").Guid.ToString("X8", System.Globalization.CultureInfo.InvariantCulture), t.Events);
        Assert.Contains(t.Lines("rung_change_leg: "), l => l.Contains("kind=gem-use edge=facility-hub", StringComparison.Ordinal) && l.Contains("ok=yes", StringComparison.Ordinal));

        var off = new RungRig(level: 15, hubGem: true);
        off.Portals(Routes, "holtburg-to-network", "network-to-facility-hub", "hub-burrow");
        off.Entry(BurrowEntry, Burrow);
        var context = off.Context(Burrow);
        context.Facts.HubGem = false;
        var (_, offStatus) = off.RunStation(new RungChangeStation(), context);

        Assert.True(offStatus == ScenarioStatus.Succeeded, string.Join(" | ", off.R.H.Log.Lines.TakeLast(12)));
        Assert.DoesNotContain("use:" + RungRig.HubGemGuid.ToString("X8", System.Globalization.CultureInfo.InvariantCulture), off.Events);
        Assert.Contains("use:" + Routes.Edge("network-to-facility-hub").Guid.ToString("X8", System.Globalization.CultureInfo.InvariantCulture), off.Events);
    }

    [Fact]
    public void A_refused_hub_gem_falls_back_to_the_portals_route_once()
    {
        var t = new RungRig(level: 15, hubGem: true) { HubGemSilent = true };
        t.Portals(Routes, "holtburg-to-network", "network-to-facility-hub", "hub-burrow");
        t.Entry(BurrowEntry, Burrow);
        var (run, status) = t.RunStation(new RungChangeStation(), t.Context(Burrow));

        Assert.True(status == ScenarioStatus.Succeeded, run.VerdictFields() + " | " + string.Join(" | ", t.R.H.Log.Lines.TakeLast(12)));
        Assert.Equal(1, t.Events.Count(e => e == "use:" + RungRig.HubGemGuid.ToString("X8", System.Globalization.CultureInfo.InvariantCulture)));
        Assert.Contains("use:" + Routes.Edge("network-to-facility-hub").Guid.ToString("X8", System.Globalization.CultureInfo.InvariantCulture), t.Events);
        Assert.Contains(t.Lines("rung_change_leg: "), l => l.Contains("kind=gem-use", StringComparison.Ordinal) && l.Contains("ok=no recovery=route-without-gem", StringComparison.Ordinal));
        Assert.Contains(t.R.H.Log.Lines, l => l.Contains("recovery=route-without-gem", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("tusker-armory", 80)]
    [InlineData("tusker-barracks", 40)]
    [InlineData("tusker-lodge", 18)]
    [InlineData("tusker-holding", 61)]
    public void A_town_stock_stop_due_at_the_Network_keeps_the_portals_on_every_way_out_to_the_hub_and_the_reason_names_it(string ground, int level)
    {
        var withGem = RungRoute.Decide(HubInput(ground, level, gem: true), Routes);
        var due = RungRoute.Decide(HubInput(ground, level, gem: true, due: [UzizDue]), Routes);
        var without = RungRoute.Decide(HubInput(ground, level, gem: false), Routes);

        Assert.Equal("gem-use:" + HubGem.Key, Shape(withGem)[0]); // the premise: with no stop due the gem is planned on this way out
        Assert.Equal(Shape(without), Shape(due));
        Assert.Equal("hop:holtburg-to-network", Shape(due)[0]);
        Assert.Contains("hub gem: not planned, the town stock stop at Archmage Sammam al-Ashiz in Uziz (Platinum Scarab) is due at town-network, which the gem skips: the portals", due.Why, StringComparison.Ordinal);
    }

    [Fact]
    public void A_stop_due_at_a_door_the_way_out_does_not_pass_leaves_the_gem_planned_and_a_plan_cut_at_the_hub_keeps_the_portals_past_a_due_door()
    {
        var elsewhere = new DueTownStop("dryreach", "Dryreach", "Ludora the Healer", ["Mana Tincture"]);
        Assert.Equal("gem-use:" + HubGem.Key, Shape(RungRoute.Decide(HubInput("tusker-armory", 80, gem: true, due: [elsewhere]), Routes))[0]);
        Assert.Equal(["hop:holtburg-to-network", "hop:network-to-facility-hub"], Shape(RungRoute.Decide(HubInput("tusker-burrow", 15, gem: true, due: [UzizDue]), Routes)).Take(2));
    }
}

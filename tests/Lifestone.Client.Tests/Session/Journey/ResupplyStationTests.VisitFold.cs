using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The town visit's steps 1 to 3 (rebind, turn-ins, the experience spend) come before its first vendor walk whoever asked for the visit, and a caller that used to walk its own vendors (the kit trip) makes the one visit's walk
/// (docs/autopilot-rules.md, "The town visit's order"; docs/session.md section 149).
/// </summary>
public sealed partial class ResupplyStationTests
{
    private static int IndexOf(Home home, string part) => home.Lines.ToList().FindIndex(l => l.Contains(part, StringComparison.Ordinal));

    [Theory]
    [InlineData(false)] // the trip's resupply with no station before it
    [InlineData(true)] // the town stop's sale
    public void The_visits_first_three_steps_come_before_its_first_vendor_walk_for_the_trips_resupply_and_the_town_stop(bool townStop)
    {
        var home = new Home(Den, 1_000, held: l => l.Keep, description: ReadBook());
        var shirt = home.Own("Shirt", 130, ClothingType, 100); // Renald buys clothing: one vendor walk
        var owed = true;
        var options = new ResupplyOptions(Loot: true, Kept: () => [shirt], Memory: home.Memory, Stop: townStop ? "the test's stop" : null);
        var run = home.Start(options, MixedDenSpells, facts: f =>
        {
            f.RebindOwed = () => owed;
            f.Rebound = _ => owed = false;
            f.HomeTurnInsDue = _ => "the Test Daily";
        });

        Assert.Equal(ScenarioStatus.Succeeded, home.Run(run, 4_000));

        var rebind = IndexOf(home, "visit step 1, rebind: a respawn proved her bind wrong");
        var rebindAfter = IndexOf(home, "visit step 1, rebind: the bind station ended");
        var turnIns = IndexOf(home, "visit step 2, turn-ins: still due at home: the Test Daily");
        var firstWalk = IndexOf(home, "walking: purpose=vendor:");
        Assert.True(rebind >= 0 && rebindAfter > rebind && turnIns > rebindAfter && firstWalk > turnIns, $"order: {rebind} {rebindAfter} {turnIns} {firstWalk}");
        Assert.True(IndexOf(home, "experience") > turnIns && IndexOf(home, "experience") < firstWalk, "the spend, or its named refusal, is step 3");
        Assert.Equal(1, home.Lines.Count(l => l.Contains("visit step 1, rebind: a respawn", StringComparison.Ordinal))); // once a visit
    }

    [Fact]
    public void A_step_with_nothing_to_do_says_so_once_by_name()
    {
        var home = new Home(Den, 1_000, held: l => l.Keep, description: ReadBook());
        var shirt = home.Own("Shirt", 130, ClothingType, 100);
        var run = home.Start(new ResupplyOptions(Loot: true, Kept: () => [shirt], Memory: home.Memory, Stop: "the test's stop"), MixedDenSpells, facts: f =>
        {
            f.RebindOwed = () => false;
            f.HomeTurnInsDue = _ => null;
        });

        Assert.Equal(ScenarioStatus.Succeeded, home.Run(run, 4_000));

        Assert.Equal(1, home.Lines.Count(l => l.Contains("visit step 1, rebind: nothing to do: her bind is not proven wrong", StringComparison.Ordinal)));
        Assert.Equal(1, home.Lines.Count(l => l.Contains("visit step 2, turn-ins: nothing to do: none wait at home", StringComparison.Ordinal)));
    }

    [Fact]
    public void A_trip_that_made_the_steps_before_its_resupply_does_not_make_them_again()
    {
        var home = new Home(Den, 1_000, held: l => l.Keep, description: ReadBook());
        var shirt = home.Own("Shirt", 130, ClothingType, 100);
        var trip = new TripPlan(Den) { PrefaceDone = true };
        var run = home.Start(new ResupplyOptions(Loot: true, Kept: () => [shirt], Memory: home.Memory, Trip: trip), MixedDenSpells, facts: f => f.RebindOwed = () => true);

        Assert.Equal(ScenarioStatus.Succeeded, home.Run(run, 4_000));

        Assert.True(home.Logged("town visit: steps 1 to 3 (rebind, turn-ins, the experience spend): made at the start of this trip"));
        Assert.False(home.Logged("visit step 1"));
    }

    [Fact]
    public void The_death_s_kit_trip_makes_the_one_visits_route_walk_and_check_after()
    {
        var home = new Home(Den, 2_000_000, held: l => l.TripUnder - 1);
        var wand = home.Ground.Supplies.Kit.Single(k => k.Slot == KitSlot.Wielded);
        var vendor = home.Ground.VendorSelling(wand.Wcid)!;
        var run = home.Start(new ResupplyOptions(Loot: true, Kit: [wand]));

        Assert.Equal(ScenarioStatus.Succeeded, home.Run(run, 4_000));

        Assert.True(home.Logged($"town visit: the route: 1. {vendor.Name} (free: buy "));
        Assert.True(home.Logged($"town visit: stop 1 of 1: {vendor.Name}"));
        Assert.True(home.Logged("town visit: check after: 1 stop(s) planned"));
        Assert.True(IndexOf(home, "visit step 3") < 0 || IndexOf(home, "visit step 1") < IndexOf(home, "town visit: the route"));
        Assert.Equal(1L, run.Bought);
    }
}

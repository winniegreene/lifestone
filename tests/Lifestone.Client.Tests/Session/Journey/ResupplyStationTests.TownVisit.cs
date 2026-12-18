using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The town visit's one walk (docs/session.md section 149, "The town visit's order"), through both callers: the trip's resupply and the town stop's sale plan the route once, walk each vendor once, put the note seller last and name
/// any vendor walked to twice. The scripted world is the Den's home town: Thelnoth sells potions, Renald buys clothing, Archmage Cindrue sells tapers and the notes and buys components.
/// </summary>
public sealed partial class ResupplyStationTests
{
    private const uint SilverPeaWcid = 8331;

    /// <summary>The four foci: with them held a pea is sold (components-pea), without them the verdict keeps the components (components-focus-missing).</summary>
    private static void OwnFoci(Home home)
    {
        foreach (var (name, wcid) in new[] { ("Foci of Enchantment", 15268u), ("Foci of Artifice", 15269u), ("Foci of Verdancy", 15270u), ("Foci of Strife", 15271u) })
        {
            home.Own(name, wcid, MiscType, 500);
        }
    }

    /// <summary>A read spellbook of one scarab spell: with every focus held, the components rule sells a pea.</summary>
    private static Lifestone.Net.Messages.PlayerDescriptionMsg ReadBook() => new() { Spells = System.Collections.Immutable.ImmutableDictionary<uint, float>.Empty.Add(MixedBolt, 2f) };

    private static string[] StopsOf(Home home) => [.. home.Lines.Where(l => l.Contains("town visit: stop ", StringComparison.Ordinal))];

    [Fact]
    public void The_trips_visit_walks_each_store_once_with_the_note_seller_last_doing_its_buys_its_peas_and_its_notes_in_that_one_stop()
    {
        var home = new Home(Den, 2_000_000, held: l => l.TripUnder - 1, description: ReadBook()); // Thelnoth's and Cindrue's lines are under their trip lines: both are buy stops
        OwnFoci(home);
        var shirt = home.Own("Shirt", 130, ClothingType, 100); // Renald buys clothing
        var pea = home.Own("Silver Pea", SilverPeaWcid, FociComponents.ComponentType, 25_000); // components-pea: sold at the vendor that buys components, Cindrue
        var run = home.Start(new ResupplyOptions(Loot: true, Kept: () => [shirt, pea], Memory: home.Memory), MixedDenSpells);

        Assert.Equal(ScenarioStatus.Succeeded, home.Run(run, 4_000));

        var names = run.Visits.Select(v => v.Vendor.Name).ToList();
        Assert.Equal(["Thelnoth Cort the Healer", "Shopkeeper Renald the Elder", "Archmage Cindrue"], names); // the buy stop, the gear sale, then the note seller last
        Assert.Equal(names.Count, names.Distinct().Count());
        Assert.Empty(TownVisitRoute.WalkedTwice(run.WalkedTo.Select(v => v)));
        var cindrue = Assert.Single(run.Visits, v => v.Vendor.Name == "Archmage Cindrue");
        Assert.True(cindrue.Buys.Count > 0); // the tapers are bought in the stop that also sells the pea
        Assert.True(cindrue.Sell);
        Assert.False(home.Vendor.State.Self.Inventory.Contains(pea));
        Assert.False(home.Vendor.State.Self.Inventory.Contains(shirt));
        Assert.True(home.Logged("town visit: the route: 1. Thelnoth Cort the Healer (free: buy "));
        Assert.True(home.Logged("-> 3. Archmage Cindrue (notes:"));
        Assert.True(home.Logged("town visit: check after: 3 stop(s) planned"));
        Assert.False(home.Logged("walked to more than once"));
        Assert.False(home.Logged("WARNING: resupply: the stock is planned once a visit"), "the buys are planned once");
        Assert.Equal(1, home.Lines.Count(l => l.Contains("walking: purpose=vendor:Archmage Cindrue (", StringComparison.Ordinal) && l.Contains("lines to buy", StringComparison.Ordinal))); // one walk line for the note seller, with its buys and its sale
    }

    [Fact]
    public void The_town_stops_visit_is_the_same_walk_with_no_buys_the_gear_buyer_first_and_the_note_seller_last()
    {
        var home = new Home(Den, 1_000, held: l => l.TripUnder - 1, description: ReadBook());
        OwnFoci(home);
        var shirt = home.Own("Shirt", 130, ClothingType, 100);
        var pea = home.Own("Silver Pea", SilverPeaWcid, FociComponents.ComponentType, 25_000);
        var run = TownStop(home, MixedDenSpells);

        Assert.Equal(ScenarioStatus.Succeeded, home.Run(run, 4_000));

        Assert.Equal(["Shopkeeper Renald the Elder", "Archmage Cindrue"], run.Visits.Select(v => v.Vendor.Name)); // the pea buyer sells the notes too: one stop, after the other sales, as on a trip
        Assert.All(run.Visits, v => Assert.Empty(v.Buys));
        Assert.Empty(TownVisitRoute.WalkedTwice(run.WalkedTo));
        Assert.Equal(0, run.Bought);
        Assert.False(home.Vendor.State.Self.Inventory.Contains(pea));
        Assert.False(home.Vendor.State.Self.Inventory.Contains(shirt));
        Assert.True(home.Logged("town visit: the route: 1. Shopkeeper Renald the Elder (answer: sell what the outfit's answer sells here) -> 2. Archmage Cindrue ("));
        Assert.True(home.Logged("town visit: check after: 2 stop(s) planned"));
        var stops = StopsOf(home).Select(l => l[(l.IndexOf("town visit:", StringComparison.Ordinal))..]).ToList();
        Assert.Equal(2, stops.Count);
        Assert.Equal("town visit: stop 1 of 2: Shopkeeper Renald the Elder (sell what the outfit's answer sells here)", stops[0]);
        Assert.StartsWith("town visit: stop 2 of 2: Archmage Cindrue (sell the peas", stops[1], StringComparison.Ordinal);
    }

    [Fact]
    public void The_note_seller_the_sale_leaves_with_nothing_to_do_is_skipped_by_name_and_not_walked_to()
    {
        var home = new Home(Den, 1_000, held: AtHerCounts, description: ReadBook());
        var shirt = home.Own("Shirt", 130, ClothingType, 100); // a sale is expected, so the note seller is planned; 1,000 of coin is under the float and no note is due when she comes to him
        var run = home.Start(new ResupplyOptions(Loot: true, Kept: () => [shirt], Memory: home.Memory), MixedDenSpells);

        Assert.Equal(ScenarioStatus.Succeeded, home.Run(run, 4_000));

        Assert.Equal(["Shopkeeper Renald the Elder"], run.Visits.Select(v => v.Vendor.Name));
        Assert.Equal(["Archmage Cindrue"], run.SkippedStops);
        Assert.Equal(["Shopkeeper Renald the Elder"], run.WalkedTo.Select(v => v.Name));
        Assert.True(home.Logged("town visit: stop 2 of 2, Archmage Cindrue, skipped: the answer sells nothing there and nothing is bought (the notes are bought after the wear, once): not walked to"));
        Assert.True(home.Logged("town visit: check after: 2 stop(s) planned, 1 walk(s) (Shopkeeper Renald the Elder), no vendor walked to twice; skipped: Archmage Cindrue"));
    }

    [Fact]
    public void The_note_seller_is_walked_to_once_for_the_notes_not_once_as_a_stop_with_nothing_to_do_and_again_for_the_notes()
    {
        // The coin is over the float, so a note is due; the stop at the seller has nothing to buy or sell, and the notes are bought after the wear (step 10): one walk to him, not two.
        var home = new Home(Den, 2_000_000, held: AtHerCounts, description: ReadBook());
        var shirt = home.Own("Shirt", 130, ClothingType, 100);
        var run = home.Start(new ResupplyOptions(Loot: true, Kept: () => [shirt], Memory: home.Memory), MixedDenSpells);

        Assert.Equal(ScenarioStatus.Succeeded, home.Run(run, 4_000));

        Assert.Contains("Archmage Cindrue", run.SkippedStops);
        Assert.Single(run.WalkedTo, v => v.Name == "Archmage Cindrue"); // the one walk is the notes' own
        Assert.Empty(TownVisitRoute.WalkedTwice(run.WalkedTo));
        Assert.True(home.Logged("purse: bought 1 x Trade Note"));
    }
}

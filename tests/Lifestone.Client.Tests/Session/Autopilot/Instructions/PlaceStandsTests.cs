using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Travel;

namespace Lifestone.Client.Tests.Session.Autopilot.Instructions;

/// <summary>
/// M7 S5 B9 (decisions E6, E8): where an order stands to act. Every fact is read back from the catalogs the stands come from (the quest files' steps, the ground profiles' vendors and town stock, the scrivener catalog and the
/// travel file), never typed: a target's stand is the catalog go step that walks to it; its place is the travel place holding the stand's landblock (<see cref="TravelRoutes.PlaceAt"/>), and a stand in no place answers
/// <c>no-route:&lt;key&gt;</c>; a vendor's key is <c>&lt;place&gt;.&lt;name slug&gt;</c> and its stand is the profile's stop cell and point.
/// </summary>
public sealed class PlaceStandsTests
{
    private static TravelRoutes Routes => TravelRoutes.Default;

    [Fact]
    public void Pathwarden_Thorolf_stands_where_the_pathwarden_quests_go_step_walks_and_that_is_holtburg()
    {
        // quests/pathwarden.json step 1: the go to Pathwarden Thorolf (its target, cell and point are the file's).
        var go = QuestCatalog.Get("pathwarden").Steps.First(s => s.Kind == QuestStepKind.Go && s.Target?.Name == "Pathwarden Thorolf");
        var stand = PlaceStands.Target("pathwarden-thorolf");

        Assert.NotNull(stand);
        Assert.Equal((go.Target!.Wcid!.Value, go.Place!.Cell, go.Place.Point), (stand.Wcid, stand.Cell, stand.Point));
        Assert.Equal(Routes.PlaceAt((ushort)(go.Place.Cell >> 16))!.Key, stand.PlaceKey);
        Assert.Equal("holtburg", stand.PlaceKey); // the place the travel file's holtburg landblocks name
        Assert.Contains("quests/pathwarden.json", stand.Source, StringComparison.Ordinal);
        Assert.Null(PlaceStands.TargetRefusal("pathwarden-thorolf"));
    }

    [Fact]
    public void An_Academy_NPC_stands_in_no_travel_place_and_is_no_route()
    {
        // quests/academy.json: the Training Master's go step stands in the Academy's landblock, which no travel place holds.
        var go = QuestCatalog.Get("academy").Steps.First(s => s.Kind == QuestStepKind.Go && s.Target?.Name == "Training Master");
        Assert.Null(Routes.PlaceAt((ushort)(go.Place!.Cell >> 16)));

        Assert.Null(PlaceStands.Target("training-master"));
        var refused = PlaceStands.TargetRefusal("training-master");
        Assert.NotNull(refused);
        Assert.Equal("no-route:training-master", refused.Refusal);
        var entry = Assert.Single(PlaceStands.Targets, t => t.Key == "training-master");
        Assert.Null(entry.PlaceKey);
        Assert.Equal(go.Target!.Wcid!.Value, entry.Wcid);
    }

    [Fact]
    public void A_target_named_only_by_a_use_stands_where_the_go_before_it_walks()
    {
        // quests/worcer-heirlooms.json: the first go names no target and walks to the Redoubt's portal; the use after it names the portal.
        var quest = QuestCatalog.Get("worcer-heirlooms");
        var use = quest.Steps.First(s => s.Kind == QuestStepKind.Use);
        var before = quest.Steps.Take(use.Index).Last(s => s.Kind == QuestStepKind.Go && s.Place is not null);
        var key = PlaceStands.Targets.Single(t => t.Wcid == use.Target!.Wcid).Key;

        var stand = PlaceStands.Target(key);

        Assert.NotNull(stand);
        Assert.Equal((before.Place!.Cell, before.Place.Point), (stand.Cell, stand.Point));
        Assert.Equal(Routes.PlaceAt((ushort)(before.Place.Cell >> 16))!.Key, stand.PlaceKey);
    }

    [Fact]
    public void An_unknown_target_is_refused_by_name()
    {
        Assert.Null(PlaceStands.Target("no-such-npc"));
        Assert.Equal("unknown-target", PlaceStands.TargetRefusal("no-such-npc")!.Refusal);
    }

    [Fact]
    public void A_Holtburg_scrivener_is_no_route_and_the_travel_file_is_unchanged()
    {
        // E8: the scrivener catalog's Holtburg scriveners stand in a landblock no travel place holds; the travel file is not edited in S5 (TODO(m7-place-a9b3)).
        var scrivener = ScrivenerCatalog.Default.Scriveners.First(s => s.Places.Any(p => p.Town == "Holtburg"));
        var place = scrivener.Places.First(p => p.Town == "Holtburg");
        Assert.Null(Routes.PlaceAt((ushort)((place.StopCell ?? place.Cell) >> 16)));

        var entry = Assert.Single(PlaceStands.Vendors, v => v.Guid == place.Guid);
        Assert.Null(entry.PlaceKey);
        Assert.StartsWith("holtburg.", entry.Key, StringComparison.Ordinal);
        Assert.Null(PlaceStands.Vendor(entry.Key));
        Assert.Equal("no-route:" + entry.Key, PlaceStands.VendorRefusal(entry.Key)!.Refusal);
    }

    [Fact]
    public void A_profile_vendor_stands_at_its_stop_cell_and_point_in_its_place()
    {
        // profiles/*.json vendors: Shopkeeper Renald the Elder's stop cell differs from his own cell, so the stand is the stop, not where he stands.
        var vendor = GroundCatalog.All.SelectMany(g => g.Vendors).First(v => v.StopCell != v.Cell);
        var entry = Assert.Single(PlaceStands.Vendors, v => v.Guid == vendor.Guid);
        var stand = PlaceStands.Vendor(entry.Key);

        Assert.NotNull(stand);
        Assert.Equal((vendor.StopCell, vendor.StopPoint ?? vendor.Point, vendor.Wcid), (stand.Cell, stand.Point, stand.Wcid));
        Assert.Equal(Routes.PlaceAt((ushort)(vendor.StopCell >> 16))!.Key, stand.PlaceKey);
        Assert.Equal(stand.PlaceKey + "." + PlaceStands.Slug(vendor.Name), stand.Key);
    }

    [Fact]
    public void Every_key_is_unique_and_a_catalog_key_and_every_listed_ware_is_listed_once()
    {
        var targets = PlaceStands.Targets.Select(t => t.Key).ToList();
        var vendors = PlaceStands.Vendors.Select(v => v.Key).ToList();
        Assert.NotEmpty(targets);
        Assert.NotEmpty(vendors);
        Assert.Equal(targets.Count, targets.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(vendors.Count, vendors.Distinct(StringComparer.Ordinal).Count());
        Assert.All(targets.Concat(vendors), k => Assert.True(InstructionKinds.IsKey(k), k));
        Assert.All(PlaceStands.Vendors, v => Assert.Equal(v.Sells.Count, v.Sells.Select(w => w.Wcid).Distinct().Count()));
        Assert.Equal(PlaceStands.Vendors.Count, PlaceStands.Vendors.Select(v => v.Guid).Distinct().Count()); // one entry per world instance
    }

    [Fact]
    public void Two_targets_of_one_name_and_two_weenies_carry_their_weenie_in_the_key()
    {
        // The quest files name several portals "Surface" (each a different weenie): a bare slug would name two things.
        var surfaces = QuestCatalog.All.SelectMany(q => q.Steps).Where(s => s.Target is { Name: "Surface", Wcid: not null }).Select(s => s.Target!.Wcid!.Value).Distinct().ToList();
        Assert.True(surfaces.Count > 1);
        foreach (var wcid in surfaces)
        {
            Assert.Equal("surface-" + wcid, PlaceStands.Targets.Single(t => t.Wcid == wcid).Key);
        }
    }

    /// <summary>The chests of a quest's own dungeon carry their weenie in the key, and the Chest an order may already name keeps its plain one.</summary>
    [Fact]
    public void A_thing_in_a_quests_own_places_leaves_the_plain_key_to_its_namesake()
    {
        Assert.Equal(["chest", "chest-2613", "chest-2614"], new[] { 5192u, 2613u, 2614u }.Select(wcid => PlaceStands.Targets.Single(t => t.Wcid == wcid).Key));
    }

    [Fact]
    public void The_sellers_of_a_ware_come_home_first_in_profile_order()
    {
        // A ware a Holtburg vendor and a vendor of another place both list (the profiles' vendors and town stock): the travel file's start place comes first.
        var home = Routes.StartPlace;
        var ware = PlaceStands.Vendors.Where(v => v.PlaceKey == home).SelectMany(v => v.Sells).Select(w => w.Wcid)
            .First(w => PlaceStands.Vendors.Any(v => v.PlaceKey is not null && v.PlaceKey != home && v.Sells.Any(s => s.Wcid == w)));

        var sellers = PlaceStands.VendorsSelling(ware).ToList();

        Assert.True(sellers.Count >= 2);
        Assert.Equal(home, sellers[0].PlaceKey);
        Assert.Contains(sellers, s => s.PlaceKey != home);
        var order = PlaceStands.Vendors.Where(v => v.PlaceKey is not null && v.Sells.Any(s => s.Wcid == ware)).OrderBy(v => v.PlaceKey == home ? 0 : 1).Select(v => v.Key);
        Assert.Equal(order, sellers.Select(s => s.Key));
    }

    [Fact]
    public void A_place_is_found_by_its_travel_key()
    {
        Assert.Same(Routes.Places.First(p => p.Key == Routes.StartPlace), PlaceStands.Place(Routes.StartPlace));
        Assert.Null(PlaceStands.Place("no-such-place"));
    }

    [Theory]
    [InlineData("Brighteyes, the Tailor", "brighteyes-the-tailor")]
    [InlineData("Oi-Tong Ye ", "oi-tong-ye")]
    [InlineData("Silencia's Magma Golem", "silencias-magma-golem")]
    [InlineData("Qalaba'r", "qalabar")]
    [InlineData("Trade Note (250,000)", "trade-note-250-000")]
    public void A_name_slug_keeps_letters_and_digits_and_drops_apostrophes(string name, string slug) => Assert.Equal(slug, PlaceStands.Slug(name));
}

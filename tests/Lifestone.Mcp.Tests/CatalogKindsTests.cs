using System.Globalization;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Travel;
using Lifestone.Mcp.Tools;

namespace Lifestone.Mcp.Tests;

/// <summary>
/// M7 S5 B15: the catalog's kinds a model names a town errand by: <c>items</c> (wcid, name, who sells it, the quests that yield it), <c>vendors</c> (key, name, place, what he sells by wcid and name, never a price) and <c>targets</c>
/// (key, name, wcid, place), each the client's own index (<see cref="ItemSources"/>, <see cref="PlaceStands"/>), never a second list; and the <c>places</c> card's arrivals and whether a go may name it. A card stays within the page cap
/// (<see cref="Catalog.PageRows"/>): a vendor's long shop is paged.
/// </summary>
public sealed class CatalogKindsTests
{
    [Fact]
    public void The_items_vendors_and_targets_hold_exactly_the_sources_and_the_stands_keys()
    {
        Assert.Equal(ItemSources.Items.Select(i => i.Wcid.ToString(CultureInfo.InvariantCulture)).Order(StringComparer.Ordinal), Keys("items"));
        Assert.Equal(PlaceStands.Vendors.Select(v => v.Key).Order(StringComparer.Ordinal), Keys("vendors"));
        Assert.Equal(PlaceStands.Targets.Select(t => t.Key).Order(StringComparer.Ordinal), Keys("targets"));
        Assert.Contains("items", Catalog.Kinds);
        Assert.Contains("vendors", Catalog.Kinds);
        Assert.Contains("targets", Catalog.Kinds);
    }

    [Fact]
    public void A_vendor_card_names_his_place_and_wares_never_a_price_and_pages_a_long_shop_within_the_cap()
    {
        var big = PlaceStands.Vendors.OrderByDescending(v => v.Sells.Count).First();
        Assert.True(big.Sells.Count > Catalog.PageRows, "no catalog vendor's shop is longer than a page: the paging is not tested");

        var first = Card("vendors", big.Key);
        Assert.Equal(big.Key, first["key"]!.GetValue<string>());
        Assert.Equal(big.Sells.Count, first["sells_count"]!.GetValue<int>());
        var sells = first["sells"]!.AsArray();
        Assert.Equal(Catalog.PageRows, sells.Count);
        Assert.Equal(big.Sells.Take(Catalog.PageRows).Select(w => w.Wcid), sells.Select(s => s!["wcid"]!.GetValue<uint>()));
        Assert.DoesNotContain("price", first.ToJsonString(), StringComparison.OrdinalIgnoreCase); // prices come from the wire, at the counter

        var second = Card("vendors", big.Key, page: 2);
        Assert.Equal(big.Sells.Skip(Catalog.PageRows).Take(Catalog.PageRows).Select(w => w.Wcid), second["sells"]!.AsArray().Select(s => s!["wcid"]!.GetValue<uint>()));

        var ware = big.Sells[^1];
        var found = Card("vendors", big.Key, query: ware.Name);
        Assert.Contains(found["sells"]!.AsArray(), s => s!["wcid"]!.GetValue<uint>() == ware.Wcid);

        var unrouted = PlaceStands.Vendors.First(v => v.PlaceKey is null);
        var card = Card("vendors", unrouted.Key);
        Assert.Null(card["place"]);
        Assert.False(card["routed"]!.GetValue<bool>());
    }

    [Fact]
    public void An_item_card_names_its_sellers_and_its_quests_within_the_cap()
    {
        var sold = ItemSources.Items.First(i => i.SoldBy.Count > 0);
        var card = Card("items", sold.Wcid.ToString(CultureInfo.InvariantCulture));
        Assert.Equal(sold.Name, card["name"]!.GetValue<string>());
        Assert.Equal(sold.SoldBy.Take(Catalog.PageRows), card["sold_by"]!.AsArray().Select(v => v!.GetValue<string>()));

        var quested = ItemSources.Items.First(i => i.Quests.Count > 0);
        Assert.Equal(quested.Quests, Card("items", quested.Wcid.ToString(CultureInfo.InvariantCulture))["quests"]!.AsArray().Select(q => q!.GetValue<string>()));
        Assert.All(ItemSources.Items.Take(200), i => Assert.True(Card("items", i.Wcid.ToString(CultureInfo.InvariantCulture))["sold_by"]!.AsArray().Count <= Catalog.PageRows));
    }

    [Fact]
    public void A_target_card_names_its_place_or_none()
    {
        var routed = PlaceStands.Targets.First(t => t.PlaceKey is not null);
        var card = Card("targets", routed.Key);
        Assert.Equal((routed.Wcid, routed.PlaceKey), (card["wcid"]!.GetValue<uint>(), card["place"]!.GetValue<string>()));
        Assert.True(card["routed"]!.GetValue<bool>());

        var lost = PlaceStands.Targets.First(t => t.PlaceKey is null);
        Assert.Null(Card("targets", lost.Key)["place"]);
        Assert.False(Card("targets", lost.Key)["routed"]!.GetValue<bool>());
    }

    [Fact]
    public void A_places_card_gains_its_arrivals_and_whether_a_go_may_name_it()
    {
        var routes = TravelRoutes.Default;
        var home = Card("places", routes.StartPlace);
        Assert.Equal(routes.Edges.Where(e => e.To == routes.StartPlace).Select(e => e.Key), home["arrivals"]!.AsArray().Select(a => a!["edge"]!.GetValue<string>()));
        var last = routes.Edges.Last(e => e.To == routes.StartPlace);
        Assert.Equal(string.Create(CultureInfo.InvariantCulture, $"0x{last.DestCell:X8}"), home["arrivals"]!.AsArray()[^1]!["cell"]!.GetValue<string>());
        Assert.True(home["go"]!.GetValue<bool>());

        // A place whose key is also a hunting ground's: a go does not name it (a ground goes by hunt).
        var ground = routes.Places.FirstOrDefault(p => GroundCatalog.TryGet(p.Key) is not null);
        if (ground is not null)
        {
            var card = Card("places", ground.Key);
            Assert.False(card["go"]!.GetValue<bool>());
            Assert.Equal("go-ground:use-hunt", card["go_refusal"]!.GetValue<string>());
        }

        Assert.All(routes.Places, p => Assert.True(Card("places", p.Key)["arrivals"]!.AsArray().Count is > 0 and <= Catalog.PageRows, p.Key));
    }

    private static JsonObject Card(string kind, string key, string? query = null, int page = 1)
    {
        var (answer, refusal) = Catalog.Answer(kind, key, query, page);
        Assert.True(answer is not null, refusal);
        return (JsonObject)answer["card"]!;
    }

    private static List<string> Keys(string kind)
    {
        var keys = new List<string>();
        for (var page = 1; ; page++)
        {
            var (answer, refusal) = Catalog.Answer(kind, null, null, page);
            Assert.True(answer is not null, refusal);
            keys.AddRange(answer["rows"]!.AsArray().Select(r => r!["key"]!.GetValue<string>()));
            if (page >= answer["pages"]!.GetValue<int>())
            {
                return [.. keys.Order(StringComparer.Ordinal)];
            }
        }
    }
}

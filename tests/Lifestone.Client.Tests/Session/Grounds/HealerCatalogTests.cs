using Lifestone.Client.Session.Grounds;

namespace Lifestone.Client.Tests.Session.Grounds;

/// <summary>The healers of the home towns (<see cref="HealerCatalog"/>): their prices by the server's rule, and that every ground has them beside its own vendors, whose wares they are not asked for.</summary>
public sealed class HealerCatalogTests
{
    [Fact]
    public void Holtburgs_healer_sells_by_his_own_rate()
    {
        var healer = Assert.Single(HealerCatalog.Default.VendorsIn("Holtburg"));
        Assert.Equal(715u, healer.Wcid);
        Assert.Equal([(628u, 14), (629u, 68), (378u, 102), (27326u, 135), (2457u, 115), (377u, 230)], healer.Sells.Select(w => (w.Wcid, w.Price)));
        Assert.Empty(HealerCatalog.Default.VendorsIn("Uziz"));
    }

    [Fact]
    public void Every_ground_finds_the_healer_of_its_home_town_and_none_of_its_own_wares_there()
    {
        foreach (var ground in GroundCatalog.All)
        {
            var healers = HealerCatalog.Default.VendorsIn(ground.Home.Town);
            Assert.NotEmpty(healers);
            foreach (var ware in healers.SelectMany(h => h.Sells))
            {
                Assert.Contains(healers, h => h.Guid == ground.SupplierOf(ware.Wcid)!.Guid);
                Assert.Equal(ware.Price, ground.SupplyPriceOf(ware.Wcid));
                Assert.Null(ground.Supplies.StockOf(ware.Wcid));
                Assert.Null(ground.PriceOf(ware.Wcid)); // the ground's own lookups name no healer
            }

            // One stop for a healer the ground's file names too: the visit groups its buys by the guid.
            foreach (var own in ground.Vendors)
            {
                Assert.All(healers.Where(h => h.Wcid == own.Wcid), h => Assert.Equal((own.Guid, own.Cell, own.Point), (h.Guid, h.Cell, h.Point)));
            }
        }
    }

    [Fact]
    public void A_file_with_a_number_that_has_no_source_or_a_field_it_does_not_know_is_refused()
    {
        const string sources = """ "sources": { "wares": "a", "factor": "a", "sells": "a", "sell_rate": "a", "places": "a" } """;
        Assert.Empty(HealerCatalog.Parse("{" + sources + """, "wares": [], "healers": [] }""").Wares);
        Assert.Throws<InvalidOperationException>(() => HealerCatalog.Parse("""{ "sources": { "wares": "a" }, "wares": [], "healers": [] }"""));
        Assert.Throws<System.Text.Json.JsonException>(() => HealerCatalog.Parse("{" + sources + """, "wares": [], "healers": [], "extra": 1 }"""));
    }
}

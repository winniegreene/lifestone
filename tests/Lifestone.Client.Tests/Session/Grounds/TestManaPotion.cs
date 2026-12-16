using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;

namespace Lifestone.Client.Tests.Session.Grounds;

/// <summary>
/// The Mana Potion line the rule gives a ground (<c>ManaPotionRule.WithLine</c>), for tests on grounds whose profile lists no such vendor ware: the tests add the line to a ground themselves. The ware is Thelnoth Cort the Healer sold at 230 pyreals
/// (<c>SELECT weenie_Class_Id FROM weenie_properties_create_list WHERE object_Id = 715 AND destination_Type = 4 AND weenie_Class_Id = 379</c>; price = max(1, ceil(1.35 x 170 - 0.1))).
/// </summary>
internal static class TestManaPotion
{
    /// <summary>A test line: the trip line is the test's own scaffolding for the counters' mechanics (no profile carries one); the keep is the rule's, which the counters apply to every Mana Potion line.</summary>
    public static StockLine LineOf(string key) => new(FighterKit.ManaPotionWcid, "Mana Potion", Lifestone.Client.Session.Vitals.ManaPotionRule.LineFor(null).Keep, 10, 0);

    /// <summary>The ware: 230 pyreals at Thelnoth Cort the Healer, 306 at Shopkeeper Yoshi Deshi of Fort Tethana (its sell rate 1.8 over Value 170).</summary>
    private static VendorWare WareAt(uint vendor) => new(FighterKit.ManaPotionWcid, "Mana Potion", vendor == 2317 ? 306 : 230);

    /// <summary><paramref name="ground"/> with the Mana Potion line and Thelnoth's ware, unless it has the line already.</summary>
    public static HuntingGround With(HuntingGround ground)
    {
        if (ground.Supplies.StockOf(FighterKit.ManaPotionWcid) is not null)
        {
            return ground;
        }

        var seller = ground.Vendors.Any(v => v.Wcid == 715) ? 715u : 2317u;
        var vendors = ground.Vendors.Select(v => v.Wcid == seller ? v with { Sells = [.. v.Sells, WareAt(seller)] } : v).ToList();
        return ground with { Vendors = vendors, Supplies = ground.Supplies with { Stock = [.. ground.Supplies.Stock, LineOf(ground.Key)] } };
    }
}

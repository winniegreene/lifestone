using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>Wren's own Holtburg shopping. Keep the field kit separate from workshop clothing.</summary>
internal static class WrenSupplies
{
    // ACE world v0.9.296 landblock_instance, create lists and prices, see docs/wren.md.
    internal static readonly GroundVendor Healer = GroundCatalog.Get(FightOptions.DefaultGround).Vendors.Single(v => v.Wcid == 715) with
    {
        Sells = [new(FighterKit.HealingKitWcid, "Handy Healing Kit", 14), new(FighterKit.PotionWcid, "Potion of Healing", 230)],
    };

    internal static readonly GroundVendor Smith = new("Sedor Wystan the Blacksmith", 712, 0x7A9B4026,
        0xA9B40100, new(87.48f, 131.04f, 66.005f), 0xA9B40100, null, 0,
        [
            new(FighterKit.MaceWcid, "Mace", 325), new(91, "Kite Shield", 150),
            new(46, "Metal Cap", 92), new(42, "Studded Leather Breastplate", 1813),
            new(63, "Studded Leather Girth", 200), new(84, "Studded Leather Leggings", 263),
            new(89, "Studded Leather Pauldrons", 138), new(38, "Studded Leather Bracers", 138),
            new(59, "Studded Leather Gauntlets", 1375),
        ]);

    internal static BotShopOrder? Next(GameState state)
    {
        if (Order(state, Healer) is not null) return Visit(Healer);
        return Order(state, Smith) is not null ? Visit(Smith) : null;
    }

    private static BotShopOrder Visit(GroundVendor vendor) => new(vendor,
        state => string.IsNullOrEmpty(WrenOffice.Read("job")) ? Order(state, vendor) : null, vendor.Sells.Count);

    internal static VendorBuyRequest? Order(GameState state, GroundVendor vendor)
    {
        if (!state.Self.Inventory.IsKnown || !state.Self.Inventory.ListsComplete) return null;
        var held = GearInventory.CountAll(state, out var missing);
        if (missing != 0) return null;
        var coins = PurseView.CoinUnreadAsZero(state);
        var room = PackView.MainPackFree(state) - GearKeep.TakeBackFreeSlots;
        foreach (var ware in vendor.Sells)
        {
            var wanted = ware.Wcid switch
            {
                FighterKit.HealingKitWcid => FighterKit.HealingKitCount,
                FighterKit.PotionWcid => FighterKit.PotionCount,
                _ => 1,
            };
            var count = wanted - held.GetValueOrDefault(ware.Wcid);
            if (count <= 0) continue;
            if (room < count || coins < count * ware.Price) return null;
            return new VendorBuyRequest(vendor.Guid, ware.Wcid, count)
            {
                VendorName = vendor.Name, WareName = ware.Name, CataloguePrice = ware.Price, ChangeNotes = false,
            };
        }
        return null;
    }
}

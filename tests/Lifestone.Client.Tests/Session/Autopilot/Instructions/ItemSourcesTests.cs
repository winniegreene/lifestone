using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Travel;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Tests.Session.Autopilot.Instructions;

/// <summary>
/// M7 S5 B10 (decision E3): where an ordered item comes from, read from the catalogs only. Each case reads its item from the catalog it names (a profile's ware, a quest file's step), never a typed wcid: a vendor that sells it, the
/// home town's first; a catalog quest's buy step; a quest reward, named by its quest, with no source; a floor or chest item, not built (<c>TODO(m7-instr-get-world-object)</c>); a hunt's item and <c>from=ground</c>, not built
/// (<c>TODO(m7-instr-get-ground)</c>); a wcid no carrier names, <c>unknown-item</c>.
/// </summary>
public sealed class ItemSourcesTests
{
    private static IEnumerable<uint> Sold => PlaceStands.Vendors.SelectMany(v => v.Sells).Select(w => w.Wcid);

    private static IEnumerable<QuestStep> Steps => QuestCatalog.All.SelectMany(q => q.Steps);

    [Fact]
    public void A_profile_ware_comes_from_its_first_seller_home_first()
    {
        // A ware a Holtburg vendor of the profiles lists (and a vendor of another place lists too).
        var home = TravelRoutes.Default.StartPlace;
        var ware = PlaceStands.Vendors.Where(v => v.PlaceKey == home).SelectMany(v => v.Sells).First(w => PlaceStands.VendorsSelling(w.Wcid).Count() >= 2);

        var source = ItemSources.Of(ware.Wcid, null, out var refusal);

        Assert.Null(refusal);
        Assert.NotNull(source);
        Assert.Equal("vendor", source.Kind);
        Assert.Equal(PlaceStands.VendorsSelling(ware.Wcid).First().Key, source.Vendor!.Key);
        Assert.Equal(home, source.Vendor.PlaceKey);
        Assert.Equal(ware.Name, ItemSources.NameOf(ware.Wcid));
        Assert.Equal(source.Vendor.Key, ItemSources.Of(ware.Wcid, "vendor", out _)!.Vendor!.Key);
    }

    [Fact]
    public void A_catalog_quests_buy_step_is_a_source_with_its_go_place()
    {
        // quests/atlan-wand.json: the buy step (from Silencia) whose ware no catalog vendor sells.
        var quest = QuestCatalog.All.First(q => q.Steps.Any(s => s.Kind == QuestStepKind.Buy && !Sold.Contains(s.Item!.Wcid!.Value)));
        var buy = quest.Steps.First(s => s.Kind == QuestStepKind.Buy);
        var go = quest.Steps.Take(buy.Index).Last(s => s.Kind == QuestStepKind.Go && s.Place is not null);

        foreach (var from in new[] { null, "quest" })
        {
            var source = ItemSources.Of(buy.Item!.Wcid!.Value, from, out var refusal);
            Assert.Null(refusal);
            Assert.NotNull(source);
            Assert.Equal(("quest-buy", quest.Key, buy.Index), (source.Kind, source.Quest!.Key, source.Step));
            Assert.Equal((go.Place!.Cell, go.Place.Point, buy.Target!.Wcid!.Value), (source.Vendor!.Cell, source.Vendor.Point, source.Vendor.Wcid));
            Assert.Equal(TravelRoutes.Default.PlaceAt((ushort)(go.Place.Cell >> 16))!.Key, source.Vendor.PlaceKey);
        }

        Assert.Equal("no-source:" + buy.Item!.Wcid, Refusal(buy.Item.Wcid!.Value, "vendor"));
    }

    [Fact]
    public void A_quest_reward_has_no_source_and_names_its_quest()
    {
        // A quest's done item no vendor sells, no buy step buys and no pick-up takes: the quest itself is the way to it.
        var quest = QuestCatalog.All.First(q => q.Done.Item?.Wcid is { } w && !Sold.Contains(w) && !Steps.Any(s => s.Item?.Wcid == w && s.Kind is QuestStepKind.Buy or QuestStepKind.PickUp or QuestStepKind.HuntUntil));
        var wcid = quest.Done.Item!.Wcid!.Value;

        Assert.Null(ItemSources.Of(wcid, null, out var refusal));
        Assert.Equal("no-source:" + wcid, refusal!.Refusal);
        Assert.Contains("quest " + quest.Key, refusal.Detail, StringComparison.Ordinal);
        Assert.Equal(quest.Done.Item.Name, ItemSources.NameOf(wcid));
    }

    [Fact]
    public void A_floor_or_chest_item_is_not_built()
    {
        // A pick-up step's item (from the floor or a chest) no vendor sells.
        var pick = Steps.First(s => s.Kind == QuestStepKind.PickUp && !Sold.Contains(s.Item!.Wcid!.Value));

        Assert.Null(ItemSources.Of(pick.Item!.Wcid!.Value, null, out var refusal));
        Assert.Equal("not-built", refusal!.Refusal);
        Assert.Contains("TODO(m7-instr-get-world-object)", refusal.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_hunts_item_and_from_ground_are_not_built_until_the_hunt()
    {
        // A hunt-until step's item (a tusk): the hunt is slice S6's lease.
        var hunt = Steps.First(s => s.Kind == QuestStepKind.HuntUntil && !Sold.Contains(s.Item!.Wcid!.Value));

        Assert.Null(ItemSources.Of(hunt.Item!.Wcid!.Value, null, out var refusal));
        Assert.Equal("not-built", refusal!.Refusal);
        Assert.Contains("TODO(m7-instr-get-ground)", refusal.Detail, StringComparison.Ordinal);
        Assert.Contains(hunt.Ground!, refusal.Detail, StringComparison.Ordinal);

        var ware = Sold.First();
        Assert.Null(ItemSources.Of(ware, "ground", out var ground));
        Assert.Equal("not-built", ground!.Refusal);
        Assert.Contains("TODO(m7-instr-get-ground)", ground.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_wcid_no_carrier_names_is_an_unknown_item()
    {
        var quests = Steps.SelectMany(s => new[] { s.Item?.Wcid, s.Expect.Item?.Wcid, s.Target?.Wcid }).Concat(QuestCatalog.All.Select(q => q.Done.Item?.Wcid)).OfType<uint>();
        var named = Sold.Concat(quests).Concat(ComponentWeenies.All.Select(c => c.Wcid)).ToHashSet();
        var unknown = named.Max() + 1;

        Assert.Null(ItemSources.NameOf(unknown));
        Assert.Null(ItemSources.Of(unknown, null, out var refusal));
        Assert.Equal("unknown-item", refusal!.Refusal);
    }

    [Fact]
    public void A_ware_only_an_unrouted_vendor_sells_is_no_route_naming_the_vendor()
    {
        // E8: a ware every catalog seller of which stands in no travel place (the Holtburg scriveners' shop has some).
        var ware = PlaceStands.Vendors.Where(v => v.PlaceKey is null).SelectMany(v => v.Sells).First(w => !PlaceStands.VendorsSelling(w.Wcid).Any() && !Steps.Any(s => s.Kind == QuestStepKind.Buy && s.Item?.Wcid == w.Wcid));
        var seller = PlaceStands.Vendors.First(v => v.Sells.Any(s => s.Wcid == ware.Wcid));

        Assert.Equal("no-route:" + seller.Key, Refusal(ware.Wcid, null));
        Assert.Equal("no-route:" + seller.Key, Refusal(ware.Wcid, "vendor"));
    }

    [Fact]
    public void Components_and_trade_notes_are_named()
    {
        var component = ComponentWeenies.All[0];
        Assert.Equal(component.Name, ItemSources.NameOf(component.Wcid));
    }

    private static string? Refusal(uint wcid, string? from)
    {
        _ = ItemSources.Of(wcid, from, out var refusal);
        return refusal?.Refusal;
    }
}

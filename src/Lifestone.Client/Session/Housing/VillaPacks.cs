using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Housing;

/// <summary>Four foci and three Packs fill the mage's side column. Move only an emptied
/// standard Pack to storage, then replace it at the home seller with the slot just freed.</summary>
internal static class VillaPacks
{
    internal static GroundVendor? Seller(JourneyContext context) =>
        context.Grounds.Prepend(context.Dungeon)
            .Where(g => g.Home.Town == context.Dungeon.Home.Town)
            .Select(g => g.VendorSelling(FighterKit.SidePackWcid))
            .FirstOrDefault(v => v is not null && Price(v) > 0);

    internal static int Price(GroundVendor vendor) => vendor.Sells.First(w => w.Wcid == FighterKit.SidePackWcid).Price;

    internal static SidePack? Choose(GameState state, GroundVendor? vendor, int installed)
    {
        var packs = PackLayout.SidePacks(state);
        if (vendor is null || packs.Count + installed < PackLayout.PacksWanted ||
            PurseView.Coin(state) < (long)Price(vendor) * (installed + 1)) return null;

        var room = PackView.MainPackFree(state) - GearKeep.TakeBackFreeSlots;
        foreach (var pack in packs.OrderBy(p => p.Count))
        {
            if (pack.Wcid == FighterKit.SidePackWcid && pack.Count <= room &&
                pack.Capacity == PackLayout.SidePackCapacity && state.Containers.ContentsNamed(pack.Guid) &&
                state.Self.Inventory.ItemsIn(pack.Guid).All(e => e.ContainerType == 0 && state.Objects.TryGet(e.Guid, out _)))
                return pack;
        }
        return null;
    }

    internal static bool Due(JourneyContext context, GameState state, VillaHouse? house)
    {
        if (context.Character != "Qwinnie" || house is null) return false;
        var memory = VillaChestMemory.For(state);
        return house.Chests.Any(c => !memory.Read(c.Guid) && memory.NeedsPack(c.Guid)) &&
            Choose(state, Seller(context), 0) is not null;
    }

    internal static int Slots(GameState state, uint pack) =>
        state.Objects.TryGet(pack, out var obj) && obj.Weenie.ItemsCapacity is > 0 and var capacity
            ? (int)capacity : 0;

    internal static bool Ready(GameState state, ContainerView chest) =>
        (chest.IsResolved || chest.Entries.All(e => state.Objects.TryGet(e.Guid, out _))) &&
        chest.Entries.Where(e => e.ContainerType == 1)
            .All(e => chest.Packs.TryGetValue(e.Guid, out var p) && p.IsResolved);

    internal static uint Destination(GameState state, ContainerView chest, bool isPack)
    {
        if (isPack)
            return chest.Entries.Count(e => e.ContainerType != 0) < VillaFacts.ChestPacks ? chest.Guid : 0;
        if (chest.Entries.Count(e => e.ContainerType == 0) < VillaFacts.ChestItems) return chest.Guid;
        return chest.Packs.Values.FirstOrDefault(p => p.IsResolved && p.Entries.Count < Slots(state, p.Guid))?.Guid ?? 0;
    }
}

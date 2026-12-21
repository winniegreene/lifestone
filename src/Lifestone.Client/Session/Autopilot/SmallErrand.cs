using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>Only optional detours can wait. The trip desk still runs the normal restock, full-pack and sale checks.</summary>
internal static class SmallErrand
{
    internal static bool Room(int free, int minimum, long burden, long capacity, int limit, int keepers) =>
        keepers == 0 && free >= Math.Max(GearKeep.TakeBackFreeSlots, minimum + 2) && capacity > 0 && burden >= 0
        && burden * 100 <= capacity * (limit - 10L);

    internal static bool Room(GameState state, LogisticsCounters counters)
    {
        var pack = state.Self.Inventory;
        if (!pack.IsKnown || !pack.ListsComplete)
        {
            return false;
        }

        var load = LootContext.Of(state);
        return Room(PackView.MainPackFree(state), counters.MinFreeSlots, load.Burden, load.Capacity, counters.CarryLimitPercent, PackRoomMemory.For(state).LoadLeftKeepers);
    }

    internal static bool Sale(TownSalePlan plan, long purse, long reserve) =>
        plan.Sells && plan.Items is > 0 and <= 5 && plan.Capacity > 0 && plan.SoldBurden * 100 <= plan.Capacity * 2
        && plan.Buyers.All(b => b.Metres >= 40 && double.IsFinite(b.Metres)) && purse >= Math.Max(150_000, reserve);

    internal static bool Storage(int items, long reviewFree, string? fetch, int takeBack, string? look) =>
        items is 1 or 2 && reviewFree >= 3 && fetch is null && takeBack == 0 && look is null;
}

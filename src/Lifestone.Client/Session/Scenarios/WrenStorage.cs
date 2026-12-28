using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>Wren files full bags and reserved casters separately. The inventory, including placement, is authoritative after every move.</summary>
internal sealed class WrenStorage(ILogSink log)
{
    internal readonly record struct Bag(uint Guid, SalvageMaterial Material, float Workmanship);
    internal readonly record struct Move(uint Item, uint Container, uint Slot);

    // Side slots in inventory order, skipping foci. Peridot overflows into the other defense pack.
    private static readonly string[][] Groups =
    [
        ["Peridot"],
        ["Zircon", "Yellow Topaz"],
        ["Red Garnet"],
        ["Green Garnet", "Opal", "White Sapphire"],
        ["Steel", "Linen"],
    ];

    internal static int PackCount => Groups.Length + 1;

    private static readonly Dictionary<uint, int> Home = Groups
        .SelectMany((names, index) => names.Select(name => (SalvageMaterials.ByName(name)!.Id, index)))
        .ToDictionary(pair => pair.Id, pair => pair.index);

    internal static readonly GroundVendor Shop = GroundCatalog.Get(FightOptions.DefaultGround).VendorSelling(FighterKit.SidePackWcid)!;

    internal static VendorBuyRequest? Order(GameState state)
    {
        var inventory = state.Self.Inventory;
        if (!inventory.IsKnown || !inventory.ListsComplete) return null;
        var ware = Shop.Sells.First(w => w.Wcid == FighterKit.SidePackWcid);
        var shortfall = PackCount - PackLayout.SidePacks(state).Count;
        var count = Math.Min(shortfall, Math.Min(PackLayout.ContainerRoom(state), PurseView.CoinUnreadAsZero(state) / ware.Price));
        return count <= 0 ? null : new VendorBuyRequest(Shop.Guid, ware.Wcid, count)
        {
            VendorName = Shop.Name, WareName = ware.Name, ContainerSlot = true, ChangeNotes = false,
        };
    }

    private Move? _pending;
    private double _retryAt;

    internal ActionHandle? File(IGameSessionView session, IReadOnlyList<Bag> bags, double now)
    {
        var state = session.State;
        var inventory = state.Self.Inventory;
        if (_pending is { } sent)
        {
            _pending = null;
            var at = inventory.Find(sent.Item);
            if (at.Container != sent.Container || at.Placement != sent.Slot)
            {
                log.Warn("wren", $"item 0x{sent.Item:X8} did not reach 0x{sent.Container:X8} slot {sent.Slot}, will recheck");
                _retryAt = now + BotBrainScenario.FileRetrySeconds;
            }
        }

        if (now < _retryAt || !inventory.ListsComplete) return null;
        var caster = WrenCasters.File(state, WrenCasters.Roster());
        if ((caster ?? (bags.Count == 0 ? null : Next(state, bags))) is not { } move) return null;
        if (inventory.Find(move.Item).Kind is not (InventoryPlaceKind.MainPack or InventoryPlaceKind.InSidePack)) return null;
        _pending = move;
        log.Info("wren", $"filing 0x{move.Item:X8} in 0x{move.Container:X8} slot {move.Slot}");
        return session.Actions.MoveToPack(move.Item, move.Container, move.Slot, ActionSource.Automation);
    }

    internal static Move? Next(GameState state, IReadOnlyList<Bag> bags)
    {
        var inv = state.Self.Inventory;
        var packs = PackLayout.SidePacks(state).Take(Groups.Length).ToList();
        if (packs.Count == 0) return null;

        // Reserve every non-salvage slot. Reconstruct the layout on reconnect or when a pack changes.
        var ordered = bags.Where(b => inv.Find(b.Guid).Kind is InventoryPlaceKind.MainPack or InventoryPlaceKind.InSidePack)
            .OrderBy(b => b.Material.Id).ThenByDescending(b => b.Workmanship).ThenBy(b => b.Guid).ToList();
        var ids = ordered.Select(b => b.Guid).ToHashSet();
        var room = packs.Select(p => p.Capacity - inv.ItemsIn(p.Guid).Count(e => !ids.Contains(e.Guid))).ToArray();
        var destination = new Dictionary<uint, uint>();
        foreach (var bag in ordered)
        {
            if (Home.TryGetValue(bag.Material.Id, out var i) && i < packs.Count && room[i] > 0)
            {
                destination[bag.Guid] = packs[i].Guid;
                room[i]--;
            }
        }

        // Fill spare slots only after each material has claimed its home. Excess stays in the main pack.
        foreach (var bag in ordered)
        {
            if (destination.ContainsKey(bag.Guid)) continue;
            var i = Array.FindIndex(room, free => free > 0);
            destination[bag.Guid] = i < 0 ? inv.Owner : packs[i].Guid;
            if (i >= 0) room[i]--;
        }

        Move? stage = null;
        foreach (var pack in packs)
        {
            var contents = inv.ItemsIn(pack.Guid);
            var desired = ordered.Where(b => destination[b.Guid] == pack.Guid).Select(b => b.Guid).ToList();
            var actual = contents.Where(e => ids.Contains(e.Guid)).Select(e => e.Guid).ToList();
            for (var i = 0; i < desired.Count; i++)
            {
                var id = desired[i];
                if (i < actual.Count && actual[i] == id) continue;
                if (pack.Free > 0 || inv.Find(id).Container == pack.Guid)
                {
                    var slot = i < actual.Count ? inv.Find(actual[i]).Placement : contents.Count;
                    return new Move(id, pack.Guid, (uint)slot);
                }

                // A cycle between full packs needs a temporary slot. Never drop anything for room.
                var outgoing = actual.FirstOrDefault(g => destination[g] != pack.Guid);
                if (outgoing != 0 && stage is null && PackView.MainPackFree(state) > 0)
                    stage = new Move(outgoing, inv.Owner, 0);
                break;
            }
        }

        return stage;
    }
}

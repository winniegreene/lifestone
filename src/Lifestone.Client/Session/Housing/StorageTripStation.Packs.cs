using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;

namespace Lifestone.Client.Session.Housing;

public sealed partial class StorageTripStation
{
    private sealed partial class Run
    {
        private bool WantsPack(PlacedThing chest) => _packShop is not null && Memory.NeedsPack(chest.Guid) &&
            VillaPacks.Choose(S.State, _packShop, _installed) is not null;

        private IEnumerable<ActionHandle?> FitPack(ContainerView chest)
        {
            if (VillaPacks.Choose(S.State, _packShop, _installed) is not { } pack) yield break;
            var inventory = S.State.Self.Inventory;
            var contents = inventory.ItemsIn(pack.Guid).ToArray();
            Stage = "empty-pack";
            foreach (var entry in contents)
            {
                if (S.State.Containers.Viewed != chest || inventory.Find(entry.Guid).Container != pack.Guid ||
                    PackView.MainPackFree(S.State) <= GearKeep.TakeBackFreeSlots) yield break;

                var transfer = S.Actions.MoveToPack(entry.Guid, 0, 0, ActionSource.Automation);
                yield return transfer;
                if (transfer.Outcome is not { Kind: ActionOutcomeKind.Confirmed } ||
                    inventory.Find(entry.Guid).Kind != InventoryPlaceKind.MainPack)
                {
                    Log($"storage: could not empty Pack 0x{pack.Guid:X8}, keeping it");
                    yield break;
                }
            }

            if (S.State.Containers.Viewed != chest || chest.Entries.Any(e => e.ContainerType != 0) ||
                inventory.Find(pack.Guid).Kind != InventoryPlaceKind.SidePack ||
                inventory.ItemsIn(pack.Guid).Count != 0 || !S.State.Containers.ContentsNamed(pack.Guid) ||
                contents.Any(e => inventory.Find(e.Guid).Kind != InventoryPlaceKind.MainPack)) yield break;

            Stage = "fit-pack";
            var thing = ThingOf(pack.Guid) with { PackSlots = pack.Capacity };
            var move = S.Actions.MoveToPack(pack.Guid, chest.Guid, 0, ActionSource.Automation);
            yield return move;
            if (move.Outcome is not { Kind: ActionOutcomeKind.Confirmed } || inventory.Contains(pack.Guid) ||
                S.State.Containers.Viewed != chest || !chest.Packs.ContainsKey(pack.Guid))
            {
                Log($"storage: could not verify Pack 0x{pack.Guid:X8} in chest 0x{chest.Guid:X8}: {Describe(move)}");
                if (!inventory.Contains(pack.Guid)) Fail("pack-unconfirmed", "Pack left inventory without a matching chest entry");
                yield break;
            }

            _installed++;
            Memory.Stored(chest.Guid, thing, S.Clock.Now);
            Log($"storage: fitted empty Pack 0x{pack.Guid:X8} in chest 0x{chest.Guid:X8} (+{pack.Capacity} slots)");
        }

        private IEnumerable<ActionHandle?> ReplacePacks()
        {
            var count = Math.Min(_installed, PackLayout.SidePacksShort(S.State));
            if (count == 0 || _packShop is not { } shop) yield break;

            Stage = "replace-packs";
            uint vendor = 0;
            foreach (var h in MeetShop(shop, g => vendor = g)) { yield return h; }
            if (vendor == 0)
            {
                Fail("pack-shop", $"could not reach {shop.Name} for {count} replacement Pack(s)");
                yield break;
            }

            var open = new VendorOpenResult();
            foreach (var h in VendorCounter.Open(S, vendor, open)) { yield return h; }
            if (!open.Opened)
            {
                Fail("pack-shop", open.Answer);
                yield break;
            }

            var before = PackLayout.SidePacks(S.State).Select(p => p.Guid).ToHashSet();
            var request = new VendorBuyRequest(vendor, FighterKit.SidePackWcid, 1)
            {
                VendorName = shop.Name, WareName = "Pack", ContainerSlot = true,
                CataloguePrice = VillaPacks.Price(shop), ChangeNotes = false,
            };
            var host = new VendorCounterHost("villa packs", Log, Until, () => PackView.MainPackFree(S.State));
            long paid = 0;
            for (var i = 1; i <= count; i++)
            {
                var result = new VendorBuyResult();
                foreach (var h in VendorCounter.Buy(S, request, result, host)) { yield return h; }
                var arrived = PackLayout.SidePacks(S.State).Count(p => p.Wcid == FighterKit.SidePackWcid && !before.Contains(p.Guid));
                if (arrived != i || PackLayout.SidePacksShort(S.State) != count - i)
                {
                    Fail("pack-replacement", $"received {arrived} of {count} Packs at {shop.Name}: {result.Why}");
                    yield break;
                }
                paid += result.Paid;
            }
            Log($"storage: bought {count} replacement Pack(s) at {shop.Name} for {paid} pyreals");
        }
    }
}

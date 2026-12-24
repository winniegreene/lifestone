using ACE.Database;
using ACE.Entity;
using ACE.Entity.Enum;
using ACE.Entity.Enum.Properties;
using ACE.Server.Entity.Actions;
using ACE.Server.Managers;
using ACE.Server.Mods;
using ACE.Server.WorldObjects;

namespace Lifestone.ServerMod;

/// <summary>ACE forgets the owner during retail deletion, before the replacement can request purge.
/// Remember the actual house on the world thread. Never infer ownership from a preferred address.</summary>
internal sealed class FreshVilla
{
    private static readonly Dictionary<uint, FormerVilla> Seen = [];
    private volatile bool stopped;

    internal FreshVilla() => WorldManager.DelayManager.EnqueueAction(new Observe(this, 0));

    internal void Stop() => stopped = true;

    private sealed class Observe(FreshVilla watch, double delay) : DelayAction(delay)
    {
        public override Tuple<IActor, IAction> Act()
        {
            if (watch.stopped) return base.Act();
            try
            {
                if ((PlayerManager.GetOnlinePlayer("Qwinnie") ?? PlayerManager.FindByName("Qwinnie")) is { Name: "Qwinnie" } p)
                {
                    if (p.HouseInstance is > 0 && p.HouseId is > 0)
                        Seen[p.Guid.Full] = new(p.Guid.Full, p.HouseId.Value, p.HouseInstance.Value);
                    else if (p.GetProperty(PropertyBool.HouseEvicted) != true)
                        Seen.Remove(p.Guid.Full);
                }
            }
            catch (Exception e)
            {
                ModManager.Log("Fresh villa ownership check failed: " + e.Message, ModManager.LogLevel.Warn);
            }
            WorldManager.DelayManager.EnqueueAction(new Observe(watch, 1));
            return base.Act();
        }
    }

    internal static void BeforePurge(uint pending, uint fresh, Action next, Action<string> fail)
    {
        if (!Seen.TryGetValue(pending, out var former))
        {
            var old = PlayerManager.GetOfflinePlayer(pending);
            if (old?.GetProperty(PropertyBool.HouseEvicted) == true || old?.HouseInstance is > 0 || old?.HousePurchaseTimestamp is > 0)
                fail("could not verify the previous owner's house");
            else
                next();
            return;
        }

        new Reset(former, pending, fresh, next, fail).Check();
    }

    private sealed class Reset(FormerVilla former, uint pending, uint fresh, Action next, Action<string> fail)
    {
        private readonly long deadline = Environment.TickCount64 + 10000;

        private sealed class Wait(Reset reset) : DelayAction(0.1)
        {
            public override Tuple<IActor, IAction> Act()
            {
                try { reset.Check(); }
                catch (Exception e) { reset.FailCheck(e); }
                return base.Act();
            }
        }

        private void FailCheck(Exception e) => fail(e.Message);

        internal void Check()
        {
            if (Environment.TickCount64 >= deadline)
            {
                fail("timed out loading the former villa and its chests");
                return;
            }
            if (PlayerManager.GetOnlinePlayer(fresh) is not { Name: "Qwinnie", Level: 1 } ||
                PlayerManager.GetOnlinePlayer(pending) != null)
            {
                fail("replacement is no longer the active fresh Qwinnie");
                return;
            }

            if (PlayerManager.GetOfflinePlayer(pending)?.GetProperty(PropertyBool.HouseEvicted) != true)
            {
                fail("ACE has not confirmed eviction of the previous owner");
                return;
            }

            var rootId = new LandblockId((((former.Instance >> 12) & 0xFFFF) << 16) | 0xFFFF);
            var block = LandblockManager.GetLandblock(rootId, false);
            if (!block.CreateWorldObjectsCompleted || block.GetObject(former.Instance) is not House root)
            {
                WorldManager.DelayManager.EnqueueAction(new Wait(this));
                return;
            }

            if (!former.MayClear(pending, fresh, root.Guid.Full, root.HouseId, root.HouseOwner, root.HouseType == HouseType.Villa) ||
                root.DungeonHouseGuid == 0 || root.DungeonLandblockID == 0)
            {
                fail("former villa is owned, changed, or has no linked basement");
                return;
            }

            var basement = LandblockManager.GetLandblock(new LandblockId(root.DungeonLandblockID), false);
            if (!basement.CreateWorldObjectsCompleted || basement.GetObject(root.DungeonHouseGuid) is not House house ||
                house.Storage.Count == 0 || house.Storage.Any(c => !c.InventoryLoaded || c.Inventory.Values.OfType<Container>().Any(b => !b.InventoryLoaded)))
            {
                WorldManager.DelayManager.EnqueueAction(new Wait(this));
                return;
            }

            // The villa survey in VillaFacts.Block1401 lists two storage links per basement.
            var chests = house.Storage;
            if (house.RootGuid.Full != former.Instance || chests.Count != 2 || chests.Any(c => c.House != house || c.IsOpen))
            {
                fail("expected two closed storage chests linked to the former villa");
                return;
            }

            var count = chests.Sum(c => c.Inventory.Count);
            foreach (var chest in chests)
            {
                foreach (var pack in chest.Inventory.Values.OfType<Container>().ToArray())
                {
                    if (!pack.ClearInventory(true)) { fail("a stored pack could not be emptied"); return; }
                }
                if (!chest.ClearInventory(true) || chest.Inventory.Count != 0)
                {
                    fail($"chest {chest.Guid} did not empty");
                    return;
                }
            }

            // Queue the read behind ACE's saves and destroys. Purge only after both reads agree.
            Verify(0);
            void Verify(int index)
            {
                if (index == chests.Count)
                {
                    Seen.Remove(pending);
                    ModManager.Log($"Fresh villa {former.House}: cleared {count} slots for {pending:X8}, verified both chests empty", ModManager.LogLevel.Info);
                    next();
                    return;
                }
                var id = chests[index].Guid.Full;
                DatabaseManager.Shard.GetInventoryInParallel(id, true, items =>
                    WorldManager.ActionQueue.EnqueueAction(new ActionEventDelegate(() =>
                    {
                        try
                        {
                            if (items.Count != 0 || chests[index].Inventory.Count != 0)
                                fail($"chest {id:X8} still contains items");
                            else Verify(index + 1);
                        }
                        catch (Exception e) { FailCheck(e); }
                    })));
            }
        }
    }
}

using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using ACE.Database;
using ACE.Database.Models.Shard;
using ACE.Entity;
using ACE.Entity.Enum;
using ACE.Entity.Enum.Properties;
using ACE.Server.Entity.Actions;
using ACE.Server.Managers;
using ACE.Server.Mods;
using ACE.Server.WorldObjects;

namespace Lifestone.ServerMod;

/// <summary>Only a paired local launcher can supply a request and confirm the durable archive.
/// The server never writes files. All reads of world objects and all mutations run on the world thread.</summary>
internal sealed class VillaResume : IDisposable
{
    private static readonly string Signal = Path.Combine(AppContext.BaseDirectory, "..", "villa-resume.request");
    private readonly CancellationTokenSource stop = new();
    private readonly Task worker;

    internal VillaResume() => worker = Task.Run(Watch);

    public void Dispose()
    {
        stop.Cancel();
        worker.Wait(TimeSpan.FromSeconds(2));
    }

    private async Task Watch()
    {
        string? last = null;
        while (!stop.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(500, stop.Token);
                if (!File.Exists(Signal)) continue;
                var id = (await File.ReadAllTextAsync(Signal, stop.Token)).Trim();
                if (id == last || !Guid.TryParseExact(id, "N", out _)) continue;
                last = id;
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
                limit.CancelAfter(TimeSpan.FromSeconds(90));
                await Serve(id, limit.Token);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { return; }
            catch (Exception e) { ModManager.Log("Villa resume failed: " + e.Message, ModManager.LogLevel.Warn); }
        }
    }

    private static async Task Serve(string id, CancellationToken token)
    {
        using var pipe = new NamedPipeClientStream(".", "ls-villa-" + id, PipeDirection.InOut,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await pipe.ConnectAsync(5000, token);
        using var reader = new StreamReader(pipe, Encoding.UTF8);
        using var writer = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true };
        try
        {
            var json = await reader.ReadLineAsync(token) ?? throw new EndOfStreamException();
            var plan = JsonSerializer.Deserialize<ResumeChests>(json, LiveCharacter.Json) ?? throw new InvalidDataException();
            plan.Validate();
            var archive = await new Check(id, plan, null, token).Run();
            await writer.WriteLineAsync(archive.AsMemory(), token);
            if (await reader.ReadLineAsync(token) != ResumeChests.Receipt(id, archive))
                throw new InvalidDataException("No matching archive receipt");
            var verified = await new Check(id, plan, archive, token).Run();
            await writer.WriteLineAsync(verified.AsMemory(), token);
        }
        catch (Exception e) when (!token.IsCancellationRequested)
        {
            await writer.WriteLineAsync(JsonSerializer.Serialize(new { error = e.Message }));
            throw;
        }
    }

    private sealed class Check(string id, ResumeChests plan, string? archived, CancellationToken token)
    {
        private readonly TaskCompletionSource<string> result = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly List<Biota> rows = [];

        internal Task<string> Run()
        {
            WorldManager.DelayManager.EnqueueAction(new Pass(this, 0));
            return result.Task.WaitAsync(token);
        }

        private sealed class Pass(Check check, double delay) : DelayAction(delay)
        {
            public override Tuple<IActor, IAction> Act()
            {
                check.Safe(check.Inspect);
                return base.Act();
            }
        }

        private void Safe(Action action)
        {
            if (result.Task.IsCompleted || token.IsCancellationRequested) return;
            try { action(); }
            catch (Exception e) { result.TrySetException(e); }
        }

        private House? LoadHouse()
        {
            var p = PlayerManager.GetOfflinePlayer(plan.Owner);
            if (p == null || PlayerManager.GetOnlinePlayer(plan.Owner) != null ||
                p.HouseInstance is not > 0 || p.HouseId is not > 0 || p.Name != "Qwinnie")
                throw new InvalidOperationException("Expected the same offline Qwinnie with a villa");
            var instance = p.HouseInstance.Value;
            var block = LandblockManager.GetLandblock(new LandblockId((((instance >> 12) & 0xFFFF) << 16) | 0xFFFF), false);
            if (!block.CreateWorldObjectsCompleted || block.GetObject(instance) is not House root) return null;
            plan.RequireOwner(p.Name, p.Guid.Full, PlayerManager.GetOnlinePlayer("Qwinnie") != null,
                instance, root.Guid.Full, root.HouseOwner, root.HouseId, p.HouseId, root.HouseType == HouseType.Villa);
            if (root.DungeonHouseGuid == 0 || root.DungeonLandblockID == 0)
                throw new InvalidOperationException("Villa has no basement");
            var basement = LandblockManager.GetLandblock(new LandblockId(root.DungeonLandblockID), false);
            if (!basement.CreateWorldObjectsCompleted || basement.GetObject(root.DungeonHouseGuid) is not House house ||
                house.Storage.Count == 0 || house.Storage.Any(c => !c.InventoryLoaded)) return null;
            if (house.RootGuid.Full != instance || house.Storage.Count != 2 ||
                house.Storage.Any(c => c.House != house || c.IsOpen))
                throw new InvalidOperationException("Expected two closed, linked chests");
            foreach (var chest in house.Storage)
                ResumeChests.RequireFlatInventory(chest.ItemCapacity, chest.Inventory.Count,
                    chest.Inventory.Values.Any(i => i.UseBackpackSlot || i is Container));
            return house;
        }

        private void Match(House house, bool empty = false)
        {
            plan.RequireMatch([.. house.Storage.Select(c => new ResumeChest(c.Guid.Full,
                [.. c.Inventory.Values.Select(i => new ResumeItem(i.Guid.Full, i.WeenieClassId, i.StackSize ?? 1))]))], empty);
        }

        private void Inspect()
        {
            var house = LoadHouse();
            if (house is null)
            {
                WorldManager.DelayManager.EnqueueAction(new Pass(this, 0.2));
                return;
            }
            Match(house);
            CheckShard(0, empty: false);
        }

        // Queue the final reads behind ACE's destroys. Before clearing, verify both inventories
        // against the shard and then re-read both on the same world tick as ClearInventory.
        private void CheckShard(int index, bool empty)
        {
            if (index == plan.Chests.Length)
            {
                var house = LoadHouse() ?? throw new InvalidOperationException("Villa unloaded");
                Match(house, empty);
                if (empty)
                {
                    result.TrySetResult("verified " + id);
                    return;
                }

                var snapshot = JsonSerializer.Serialize(new
                {
                    format = "lifestone-villa-v1", id, owner = plan.Owner, house = house.RootGuid.Full,
                    chests = plan.Chests,
                    items = rows.OrderBy(i => i.Id),
                }, LiveCharacter.Json);
                if (archived == null)
                {
                    result.TrySetResult(snapshot);
                    return;
                }
                if (archived != snapshot) throw new InvalidOperationException("The villa changed after archiving");
                token.ThrowIfCancellationRequested();
                foreach (var chest in house.Storage)
                    if (chest.Inventory.Count > 0 && (!chest.ClearInventory(true) || chest.Inventory.Count != 0))
                        throw new InvalidOperationException($"ACE could not empty chest {chest.Guid}");
                CheckShard(0, empty: true);
                return;
            }

            var expected = plan.Chests[index];
            DatabaseManager.Shard.GetInventoryInParallel(expected.Guid, true, items =>
                WorldManager.ActionQueue.EnqueueAction(new ActionEventDelegate(() => Safe(() =>
                {
                    var actual = items.Select(i => new ResumeItem(i.Id, i.WeenieClassId,
                        i.BiotaPropertiesInt.SingleOrDefault(p => p.Type == (ushort)PropertyInt.StackSize)?.Value ?? 1));
                    if (empty ? items.Count != 0 : !actual.OrderBy(i => i.Guid).SequenceEqual(expected.Items.OrderBy(i => i.Guid)))
                        throw new InvalidOperationException($"Shard contents differ for chest {expected.Guid:X8}");
                    rows.AddRange(items);
                    CheckShard(index + 1, empty);
                }))));
        }
    }
}

// Ported from ACEmulator/ACE@95ef426d Source/ACE.Database/ShardDatabase.cs GetPossessedBiotasInParallel, Source/ACE.Database/Adapter/BiotaConverter.cs
// ConvertToEntityBiota, Source/ACE.Server/Factories/WorldObjectFactory.cs CreateWorldObject(Biota) and Source/ACE.Server/WorldObjects/Player_Inventory.cs
// TryCreateInInventoryWithNetworking (AGPL-3.0) with changes: the call sequence only (the source character's possessed biotas read on the shard
// database's worker, the one item converted to an entity biota, a new dynamic guid, the object made from the biota as ACE restores one from the
// database, then the caller's pack), at Player level for Dora only; the rows that say where the source item is and whose it is, and its
// enchantments, are left out (ItemCloneRules); a pack with no room is an answer, and the object is destroyed to release its guid; one
// machine-readable reply.
using ACE.Database;
using ACE.Database.Adapter;
using ACE.Entity.Enum;
using ACE.Entity.Enum.Properties;
using ACE.Server.Entity.Actions;
using ACE.Server.Factories;
using ACE.Server.Managers;
using ACE.Server.Mods;
using ACE.Server.WorldObjects;
using Lifestone.ServerTools;
using EntityBiota = ACE.Entity.Models.Biota;

namespace Lifestone.ServerMod;

/// <summary><c>@lifestone item clone "&lt;character&gt;" &lt;guid&gt;</c>: clones one item of another character into Dora's pack (<see cref="ItemCloneData"/>).</summary>
/// <remarks>
/// <para><b>The steps.</b> The refusals that need nothing read come first, on the world thread (<see cref="ItemCloneRules.EarlyRefusal"/>; the source's name is looked up in
/// PlayerManager.FindByName, PlayerManager.cs:516-532, a read under the manager's lock, online or not). The source's items are then read as last saved:
/// <c>SerializedShardDatabase.GetPossessedBiotasInParallel</c> (SerializedShardDatabase.cs:176-183) runs ShardDatabase.GetPossessedBiotasInParallel (ShardDatabase.cs:439-446), the
/// biotas whose Container is the character or one of its packs and those whose Wielder is the character, on the shard database's one worker, so every save queued before it has
/// landed. An item that is not among them is refused (<see cref="ItemCloneRules.ItemRefusal"/>). The item's row is converted to an entity biota there
/// (BiotaConverter.ConvertToEntityBiota, a copy that shares nothing with the database context).</para>
/// <para><b>The clone</b> is made back on the world's action queue, as CharVerb hands its work there: the biota gets a new dynamic guid (GuidManager.NewDynamicGuid, as
/// WorldObjectFactory.CreateNewWorldObject takes one), loses the rows <see cref="ItemCloneRules.Plan"/> names, and becomes an object through
/// WorldObjectFactory.CreateWorldObject(Biota) (WorldObjectFactory.cs:150), the constructor ACE restores a saved object with, so every property row is the source's. The pack takes it
/// through TryCreateInInventoryWithNetworking (Player_Inventory.cs:82-115), which tells the client and saves the new biota (SaveBiotaToDatabase; ShardDatabase.SaveBiota adds a
/// biota it does not find). The source item and the source character are only read.</para>
/// </remarks>
internal static class ItemCloneVerb
{
    /// <summary>Starts the clone of the item named by <paramref name="request"/> for <paramref name="player"/>; answers once, later.</summary>
    public static void Run(ToolCall call, Player player, ItemCloneRequest request)
    {
        if (player.IsLoggingOut)
        {
            call.Fail(ToolErrors.Busy, "you are logging out");
            return;
        }

        if (ItemCloneRules.EarlyRefusal(player.Name, request.Source) is { } early)
        {
            call.Fail(early);
            return;
        }

        var source = PlayerManager.FindByName(request.Source);
        if (ItemCloneRules.SourceRefusal(request.Source, source is not null) is { } unknown)
        {
            call.Fail(unknown);
            return;
        }

        var sourceGuid = source!.Guid.Full;
        var sourceName = source.Name;
        DatabaseManager.Shard.GetPossessedBiotasInParallel(sourceGuid, possessed => OnShardWorker(call, player, request, sourceName, sourceGuid, possessed));
    }

    /// <summary>Runs on the shard database's worker: finds the item among the source's possessions and converts its row.</summary>
    private static void OnShardWorker(ToolCall call, Player player, ItemCloneRequest request, string sourceName, uint sourceGuid, ACE.Database.Entity.PossessedBiotas possessed)
    {
        try
        {
            var row = possessed.Inventory.Concat(possessed.WieldedItems).FirstOrDefault(b => b.Id == request.Item);
            if (ItemCloneRules.ItemRefusal(sourceName, request.Item, row is not null, row?.WeenieType == (int)WeenieType.Container) is { } refusal)
            {
                call.Fail(refusal);
                return;
            }

            var biota = BiotaConverter.ConvertToEntityBiota(row!);
            WorldManager.ActionQueue.EnqueueAction(new ActionEventDelegate(() => OnWorldThread(call, player, request, sourceName, sourceGuid, biota)));
        }
        catch (Exception e)
        {
            call.Crashed(e);
        }
    }

    /// <summary>Runs on the world's action queue: the new guid, the rows left out, the object and the pack.</summary>
    private static void OnWorldThread(ToolCall call, Player player, ItemCloneRequest request, string sourceName, uint sourceGuid, EntityBiota biota)
    {
        try
        {
            if (player.IsLoggingOut)
            {
                call.Fail(ToolErrors.Busy, "you are logging out");
                return;
            }

            var iids = (biota.PropertiesIID ?? new Dictionary<PropertyInstanceId, uint>()).ToDictionary(p => (ushort)p.Key, p => p.Value);
            var plan = ItemCloneRules.Plan(iids, (biota.PropertiesInt?.Keys ?? []).Select(k => (ushort)k), sourceGuid, player.Guid.Full, biota.PropertiesPosition?.Count ?? 0, biota.PropertiesEnchantmentRegistry?.Count ?? 0);
            biota.PropertiesIID = plan.Iids.ToDictionary(p => (PropertyInstanceId)p.Key, p => p.Value);
            foreach (var type in plan.DropInts)
            {
                biota.PropertiesInt!.Remove((PropertyInt)type);
            }

            biota.PropertiesPosition?.Clear();
            biota.PropertiesEnchantmentRegistry?.Clear();
            var guid = GuidManager.NewDynamicGuid();
            biota.Id = guid.Full;
            var item = WorldObjectFactory.CreateWorldObject(biota);
            if (item is null)
            {
                GuidManager.RecycleDynamicGuid(guid);
                ModManager.Log("Lifestone tool failed: verb=item clone: ACE made no object for weenie " + biota.WeenieClassId + " (type " + biota.WeenieType + ")", ModManager.LogLevel.Error);
                call.Fail(ToolErrors.Failed, "ACE could not make an object of weenie " + biota.WeenieClassId);
                return;
            }

            var data = new ItemCloneData(
                item.Guid.Full, request.Item, sourceName, biota.WeenieClassId, item.Name ?? string.Empty, item.StackSize ?? 1,
                biota.PropertiesInt?.Count ?? 0, biota.PropertiesInt64?.Count ?? 0, biota.PropertiesFloat?.Count ?? 0, biota.PropertiesBool?.Count ?? 0, biota.PropertiesString?.Count ?? 0,
                biota.PropertiesDID?.Count ?? 0, biota.PropertiesIID.Count, biota.PropertiesSpellBook?.Count ?? 0, plan.Dropped, plan.Remapped);
            if (!player.TryCreateInInventoryWithNetworking(item))
            {
                item.Destroy();
                call.Fail(ToolErrors.NoRoom, "your pack has no room for " + data.Name + "; make space or lighten your load");
                return;
            }

            call.Succeed(request, data, data.Describe());
        }
        catch (Exception e)
        {
            call.Crashed(e);
        }
    }
}

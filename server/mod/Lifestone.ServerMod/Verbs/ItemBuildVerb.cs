// Ported from ACEmulator/ACE@95ef426d Source/ACE.Entity/Adapter/WeenieConverter.cs ConvertToBiota, Source/ACE.Server/Factories/WorldObjectFactory.cs CreateWorldObject(Biota), Source/ACE.Server/WorldObjects/Container.cs
// TryAddToInventory and Source/ACE.Server/WorldObjects/Player_Inventory.cs TryCreateInInventoryWithNetworking (AGPL-3.0) with changes: the call sequence only (the weenie's biota, every property table replaced by
// the request's rows, a new dynamic guid, the object made from the biota as ACE restores one from the database, then the main pack or one side pack at the asked place), at Player level for the test accounts
// only (ItemBuildRules); the container is chosen by the request where TryCreateInInventoryWithNetworking takes the main pack, and the place by the request where it takes the front; a pack with no room is an answer,
// and the object is destroyed to release its guid; one machine-readable reply.
using ACE.Database;
using ACE.Entity;
using ACE.Entity.Adapter;
using ACE.Entity.Enum;
using ACE.Entity.Enum.Properties;
using ACE.Server.Command.Handlers;
using ACE.Server.Factories;
using ACE.Server.Managers;
using ACE.Server.Mods;
using ACE.Server.Network.GameEvent.Events;
using ACE.Server.Network.GameMessages.Messages;
using ACE.Server.WorldObjects;
using Lifestone.ServerTools;

namespace Lifestone.ServerMod;

/// <summary><c>@lifestone item build &lt;wcid&gt; &lt;main|guid&gt; &lt;position&gt; &lt;rows&gt;</c>: builds one item from the property rows of a character file and puts it in the caller's pack (<see cref="ItemBuildData"/>).</summary>
/// <remarks>
/// <para><b>The steps.</b> The refusals that need nothing read come first (<see cref="ItemBuildRules.EarlyRefusal"/>: the caller's account), then the weenie as <c>@ci</c> checks it (<see cref="ItemCreateRules.Refusal"/>, the
/// cached world-database weenie), then the rows (<see cref="ItemBuildRules.RowsRefusal"/>: a row the pack sets, or one whose id ACE's enum does not define, is refused by name, never dropped), then the container
/// (<see cref="ItemBuildRules.ContainerRefusal"/>: the caller's main pack, or a side pack in it).</para>
/// <para><b>The build.</b> The weenie's biota (<c>WeenieConverter.ConvertToBiota</c>, ACE.Entity/Adapter/WeenieConverter.cs:13, a copy that shares nothing with the cache) keeps the weenie's tables a rebuilt item takes from it
/// (palettes, emotes, generators) and has every property table replaced by the request's rows, so each row is the file's. It gets a new dynamic guid (GuidManager.NewDynamicGuid, as WorldObjectFactory.CreateNewWorldObject
/// takes one) and becomes an object through WorldObjectFactory.CreateWorldObject(Biota) (WorldObjectFactory.cs:150), the constructor ACE restores a saved object with. The container takes it with Container.TryAddToInventory
/// (Container.cs:499-575, the caller's burden checked first when the container is a side pack, whose own check ACE skips) at the asked place, and the client is told as TryCreateInInventoryWithNetworking tells it
/// (Player_Inventory.cs:82-115): the object, its container and the caller's burden; ACE's save of the new object is the same call that method makes.</para>
/// <para>The command runs on ACE's world thread, as <c>item</c> does.</para>
/// </remarks>
internal static class ItemBuildVerb
{
    /// <summary>Builds the item for <paramref name="player"/> and answers once with what was built, or why not.</summary>
    public static void Run(ToolCall call, Player player, ItemBuildRequest request)
    {
        if (player.IsLoggingOut)
        {
            call.Fail(ToolErrors.Busy, "you are logging out");
            return;
        }

        if (ItemBuildRules.EarlyRefusal(player.Session.Account) is { } early)
        {
            call.Fail(early);
            return;
        }

        var weenie = DatabaseManager.World.GetCachedWeenie(request.Wcid);
        var weenieRefusal = ItemCreateRules.Refusal(
            request.Wcid,
            weenie is not null,
            weenie is not null && AdminCommands.VerifyCreateWeenieType(weenie.WeenieType),
            weenie?.WeenieType.ToString() ?? string.Empty,
            weenie is not null && ACE.Entity.Models.WeenieExtensions.IsStuck(weenie));
        if (weenieRefusal is not null)
        {
            call.Fail(weenieRefusal);
            return;
        }

        if (ItemBuildRules.RowsRefusal(request.Rows, IsDefined) is { } rowsRefusal)
        {
            call.Fail(rowsRefusal);
            return;
        }

        Container target = player;
        if (request.Container != 0)
        {
            var held = player.Inventory.TryGetValue(new ObjectGuid(request.Container), out var pack);
            if (ItemBuildRules.ContainerRefusal(request.Container, held, pack is Container) is { } containerRefusal)
            {
                call.Fail(containerRefusal);
                return;
            }

            target = (Container)pack!;
        }

        var guid = GuidManager.NewDynamicGuid();
        var biota = weenie!.ConvertToBiota(guid.Full);
        ApplyRows(biota, request.Rows);
        if (biota.WeenieType == WeenieType.Container)
        {
            // A pack is saved with the burden and value of what it holds counted in its own, and it is built empty: each item put in adds its own to the pack again (Container.cs:520-528). So the pack starts at its weenie's own.
            RestartAtWeenie(biota, weenie!, PropertyInt.EncumbranceVal);
            RestartAtWeenie(biota, weenie!, PropertyInt.Value);
        }

        var item = WorldObjectFactory.CreateWorldObject(biota);
        if (item is null)
        {
            GuidManager.RecycleDynamicGuid(guid);
            ModManager.Log("Lifestone tool failed: verb=item build: ACE made no object for weenie " + request.Wcid + " (type " + biota.WeenieType + ")", ModManager.LogLevel.Error);
            call.Fail(ToolErrors.Failed, "ACE could not make an object of weenie " + request.Wcid);
            return;
        }

        var position = ItemBuildRules.Position(request.Position, target.Inventory.Values.Count(i => i.UseBackpackSlot == item.UseBackpackSlot));
        var data = new ItemBuildData(
            item.Guid.Full, request.Wcid, item.Name ?? string.Empty, item.StackSize ?? 1, target.Guid.Full, position,
            biota.PropertiesInt?.Count ?? 0, biota.PropertiesInt64?.Count ?? 0, biota.PropertiesFloat?.Count ?? 0, biota.PropertiesBool?.Count ?? 0, biota.PropertiesString?.Count ?? 0,
            biota.PropertiesDID?.Count ?? 0, biota.PropertiesIID?.Count ?? 0, biota.PropertiesSpellBook?.Count ?? 0);
        if (!TryPut(player, target, item, position))
        {
            item.Destroy();
            call.Fail(ToolErrors.NoRoom, "your pack has no room for " + data.Name + "; make space or lighten your load");
            return;
        }

        call.Succeed(request, data, data.Describe());
    }

    /// <summary>Whether ACE's enum for the kind defines the id (<c>Enum.IsDefined</c>), or the spell table holds the spell.</summary>
    private static bool IsDefined(ItemRowKind kind, ushort id) => kind switch
    {
        ItemRowKind.Int => Enum.IsDefined((PropertyInt)id),
        ItemRowKind.Int64 => Enum.IsDefined((PropertyInt64)id),
        ItemRowKind.Float => Enum.IsDefined((PropertyFloat)id),
        ItemRowKind.Bool => Enum.IsDefined((PropertyBool)id),
        ItemRowKind.String => Enum.IsDefined((PropertyString)id),
        ItemRowKind.Did => Enum.IsDefined((PropertyDataId)id),
        ItemRowKind.Iid => Enum.IsDefined((PropertyInstanceId)id),
        _ => ACE.DatLoader.DatManager.PortalDat.SpellTable.Spells.ContainsKey(id),
    };

    /// <summary>Replaces each property table of <paramref name="biota"/> with the request's rows of its kind (null when it has none), and its spell book with the request's spells.</summary>
    private static void ApplyRows(ACE.Entity.Models.Biota biota, IReadOnlyList<ItemRow> rows)
    {
        Dictionary<TKey, TValue>? Of<TKey, TValue>(ItemRowKind kind, Func<ItemRow, TKey> key, Func<ItemRow, TValue> value)
            where TKey : notnull
        {
            var picked = rows.Where(r => r.Kind == kind).ToArray();
            return picked.Length == 0 ? null : picked.ToDictionary(key, value);
        }

        biota.PropertiesInt = Of(ItemRowKind.Int, r => (PropertyInt)r.Id, r => checked((int)r.Whole));
        biota.PropertiesInt64 = Of(ItemRowKind.Int64, r => (PropertyInt64)r.Id, r => r.Whole);
        biota.PropertiesFloat = Of(ItemRowKind.Float, r => (PropertyFloat)r.Id, r => r.Real);
        biota.PropertiesBool = Of(ItemRowKind.Bool, r => (PropertyBool)r.Id, r => r.Whole != 0);
        biota.PropertiesString = Of(ItemRowKind.String, r => (PropertyString)r.Id, r => r.Text ?? string.Empty);
        biota.PropertiesDID = Of(ItemRowKind.Did, r => (PropertyDataId)r.Id, r => checked((uint)r.Whole));
        biota.PropertiesIID = Of(ItemRowKind.Iid, r => (PropertyInstanceId)r.Id, r => checked((uint)r.Whole));
        biota.PropertiesSpellBook = Of(ItemRowKind.Spell, r => (int)r.Id, r => (float)r.Real);
    }

    /// <summary>Gives <paramref name="biota"/> the weenie's own value of <paramref name="property"/>, or none when the weenie has none.</summary>
    private static void RestartAtWeenie(ACE.Entity.Models.Biota biota, ACE.Entity.Models.Weenie weenie, PropertyInt property)
    {
        if (weenie.PropertiesInt is { } own && own.TryGetValue(property, out var value))
        {
            (biota.PropertiesInt ??= new Dictionary<PropertyInt, int>())[property] = value;
        }
        else
        {
            biota.PropertiesInt?.Remove(property);
        }
    }

    /// <summary>
    /// Puts <paramref name="item"/> in <paramref name="target"/> at <paramref name="position"/> and tells the client, as TryCreateInInventoryWithNetworking does for the main pack. The main pack (the caller's own
    /// Container.TryAddToInventory) counts the item in the caller's burden and value itself; a side pack counts it in its own, and the caller's are counted here, as Container.cs:520-528 does after a side pack takes it.
    /// </summary>
    private static bool TryPut(Player player, Container target, WorldObject item, int position)
    {
        if (target != player)
        {
            if (!player.HasEnoughBurdenToAddToInventory(item) || !target.TryAddToInventory(item, out _, position, limitToMainPackOnly: true, burdenCheck: false))
            {
                return false;
            }

            player.EncumbranceVal = (player.EncumbranceVal ?? 0) + (item.EncumbranceVal ?? 0);
            player.Value = (player.Value ?? 0) + (item.Value ?? 0);
        }
        else if (!player.TryAddToInventory(item, out _, position, limitToMainPackOnly: true))
        {
            return false;
        }

        var session = player.Session;
        session.Network.EnqueueSend(new GameMessageCreateObject(item));
        if (item is Container pack)
        {
            session.Network.EnqueueSend(new GameEventViewContents(session, pack));
        }

        session.Network.EnqueueSend(
            new GameEventItemServerSaysContainId(session, item, target),
            new GameMessagePrivateUpdatePropertyInt(player, PropertyInt.EncumbranceVal, player.EncumbranceVal ?? 0));
        if (item.WeenieType is WeenieType.Coin or WeenieType.Container)
        {
            UpdateCoinValue(player);
        }

        item.SaveBiotaToDatabase();
        return true;
    }

    /// <summary>
    /// ACE's Player.UpdateCoinValue (Player_Commerce.cs:319) is private and runs after every pack change that moves a coin or a pack: it totals the caller's pyreals for the client. It is called by reflection; ACE's own
    /// next pack change or login totals them if this build has no such method, which is said loudly.
    /// </summary>
    private static void UpdateCoinValue(Player player)
    {
        var method = typeof(Player).GetMethod("UpdateCoinValue", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, [typeof(bool)]);
        if (method is null)
        {
            ModManager.Log("Lifestone tool: item build: this ACE build has no Player.UpdateCoinValue(bool); the caller's pyreal total is stale until ACE's next pack change (TODO(item-build-coin-value))", ModManager.LogLevel.Warn);
            return;
        }

        method.Invoke(player, [true]);
    }
}

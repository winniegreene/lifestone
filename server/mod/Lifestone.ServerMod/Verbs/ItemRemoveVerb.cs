// Ported from ACEmulator/ACE@95ef426d Source/ACE.Server/WorldObjects/Player_Inventory.cs TryConsumeFromInventoryWithNetworking (AGPL-3.0) with changes: the call only, at Player level for the test accounts
// only (ItemBuildRules), for an item the caller holds in a pack that holds no other item; one machine-readable reply.
using ACE.Server.Managers;
using ACE.Server.Mods;
using ACE.Server.WorldObjects;
using Lifestone.ServerTools;

namespace Lifestone.ServerMod;

/// <summary><c>@lifestone item remove &lt;guid&gt;</c>: removes one item from the caller's pack for good (<see cref="ItemRemoveData"/>).</summary>
/// <remarks>
/// <para>It exists for what no player action removes: ACE refuses a player's drop of an attuned item (<c>Player.HandleActionDropItem</c> answers <c>WeenieError.AttunedItem</c>, Player_Inventory.cs:1389-1393 @95ef426d),
/// and a new character starts with some, which a character file's items need the room of. The steps: the refusals that need nothing read come first (<see cref="ItemBuildRules.EarlyRefusal"/>: the caller's account),
/// then the item (<see cref="ItemBuildRules.RemoveRefusal"/>: one the caller holds in its main pack or a side pack, never a worn one, and none that holds other items). ACE's own consume path removes it
/// (<c>TryConsumeFromInventoryWithNetworking</c>: out of the pack, the client told, the object destroyed, the burden sent).</para>
/// <para>The command runs on ACE's world thread, as <c>item</c> does.</para>
/// </remarks>
internal static class ItemRemoveVerb
{
    /// <summary>Removes the item from <paramref name="player"/>'s pack and answers once with what left, or why not.</summary>
    public static void Run(ToolCall call, Player player, ItemRemoveRequest request)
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

        var item = player.FindObject(request.Item, Player.SearchLocations.MyInventory);
        if (ItemBuildRules.RemoveRefusal(request.Item, item is not null, item is Container { Inventory.Count: > 0 }) is { } refusal)
        {
            call.Fail(refusal);
            return;
        }

        var data = new ItemRemoveData(item!.Guid.Full, item.WeenieClassId, item.Name ?? string.Empty, item.StackSize ?? 1);
        if (!player.TryConsumeFromInventoryWithNetworking(item!))
        {
            ModManager.Log("Lifestone tool failed: verb=item remove: ACE would not remove 0x" + request.Item.ToString("X8", System.Globalization.CultureInfo.InvariantCulture), ModManager.LogLevel.Error);
            call.Fail(ToolErrors.Failed, "ACE would not remove " + data.Name + " from your pack");
            return;
        }

        call.Succeed(request, data, data.Describe());
    }
}

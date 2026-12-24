using System.Security.Cryptography;
using System.Text;

namespace Lifestone.ServerMod;

internal sealed record ResumeItem(uint Guid, uint Wcid, int Count);
internal sealed record ResumeChest(uint Guid, ResumeItem[] Items);

/// <summary>One archived, explicitly requested inventory. No wildcard owner or chest.</summary>
internal sealed record ResumeChests(uint Owner, ResumeChest[] Chests, uint House = 0)
{
    internal void Validate()
    {
        if (Owner == 0 || Chests is not { Length: 2 } || Chests[0].Guid == Chests[1].Guid)
            throw new InvalidDataException("Expected an owner and two distinct villa chests");

        var seen = new HashSet<uint> { Owner };
        foreach (var chest in Chests)
        {
            if (chest.Guid == 0 || !seen.Add(chest.Guid) || chest.Items is null)
                throw new InvalidDataException("Invalid villa chest");
            foreach (var item in chest.Items)
                if (item.Guid == 0 || !seen.Add(item.Guid) || item.Wcid == 0 || item.Count <= 0)
                    throw new InvalidDataException("Invalid or duplicate villa item");
        }
    }

    internal static void RequireFlatInventory(int? capacity, int used, bool packOccupied)
    {
        if (packOccupied || capacity is null or <= 0 || used > capacity)
            throw new InvalidOperationException("Villa chest has a pack, nested container or invalid item count");
    }

    internal void RequireOwner(string? name, uint player, bool online, uint instance, uint root,
        uint? owner, uint? houseId, uint? playerHouseId, bool villa)
    {
        if (online || name != "Qwinnie" || player != Owner || owner != Owner || instance == 0 ||
            instance != root || (House != 0 && root != House) || !villa || houseId is null or 0 || houseId != playerHouseId)
            throw new InvalidOperationException("Qwinnie must be offline and still own the linked villa");
    }

    internal void RequireMatch(ResumeChest[] live, bool empty = false)
    {
        var actual = new ResumeChests(Owner, live);
        actual.Validate();
        foreach (var chest in Chests)
        {
            var now = live.SingleOrDefault(c => c.Guid == chest.Guid);
            if (now == null || (empty ? now.Items.Length != 0 :
                !now.Items.OrderBy(i => i.Guid).SequenceEqual(chest.Items.OrderBy(i => i.Guid))))
                throw new InvalidOperationException($"Chest {chest.Guid:X8} differs from the expected inventory");
        }
    }

    internal static string Receipt(string id, string archive) =>
        $"archived {id} {Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(archive)))}";
}

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Lifestone.Client.Avatars;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Session.Autopilot.Steer;

/// <summary>
/// The <c>gear</c> value the <c>doll_render</c> report and the doll sheet share (docs/autopilot-steer-contract.md, "The doll picture"): one hash of what she wears and how her figure is dressed, so the gear page knows
/// when its picture is old. Equal hashes mean the same worn pieces in the same slots, each with the same ObjDesc, on the same figure ObjDesc.
/// </summary>
public static class SteerGearHash
{
    /// <summary>
    /// The hash of <paramref name="state"/>'s worn gear: her own ObjDesc (<see cref="Lifestone.Data.Appearance.ObjDesc.CacheKey"/> of the player's model), then each equipped piece by guid order with its slot mask and its ObjDesc (empty when the piece is not in the
    /// object table). Sixteen lower-case hex digits, the first eight bytes of the text's SHA-256.
    /// </summary>
    /// <param name="state">The read model.</param>
    public static string Of(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var text = new StringBuilder(256);
        text.Append(state.Objects.TryGet(state.Self.Guid, out var self) ? AvatarWire.ToObjDesc(self.Model).CacheKey : string.Empty);
        var equipped = state.Self.Inventory.Equipped;
        var order = new EquippedItem[equipped.Count];
        for (var i = 0; i < order.Length; i++)
        {
            order[i] = equipped[i];
        }

        Array.Sort(order, static (a, b) => a.Guid != b.Guid ? a.Guid.CompareTo(b.Guid) : a.Location.CompareTo(b.Location));
        foreach (var piece in order)
        {
            text.Append(CultureInfo.InvariantCulture, $";{piece.Guid:X8}@{piece.Location:X8}=");
            if (state.Objects.TryGet(piece.Guid, out var item))
            {
                text.Append(AvatarWire.ToObjDesc(item.Model).CacheKey);
            }
        }

        Span<byte> digest = stackalloc byte[32];
        SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString()), digest);
        return Convert.ToHexStringLower(digest[..8]);
    }
}

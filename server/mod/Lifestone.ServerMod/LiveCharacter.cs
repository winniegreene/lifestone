using System.Text.Json;
using System.Text.Json.Serialization;
using ACE.Database.Adapter;
using ACE.Database.Models.Shard;
using ACE.Server.WorldObjects;

namespace Lifestone.ServerMod;

/// <summary>ACE's in-memory equivalent of a login save. Shared by the local
/// recorder and FightSim. Never serialize Player, Session or Account.</summary>
internal sealed record LiveCharacter(
    string Format, string Sprint, long Sequence, DateTimeOffset Utc, string Reason,
    string Character, int Level, int PreviousLevel, long Xp, string AccountName,
    JsonElement CharacterRow, Biota PlayerRow, Biota[] Inventory, Biota[] Wielded)
{
    public const string Version = "lifestone-live-character-v1";

    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        ReferenceHandler = ReferenceHandler.IgnoreCycles,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };

    // World thread only. Detach every row before handing the snapshot to the writer.
    public static LiveCharacter Capture(Player player, string account, string sprint, long seq, int previous, string reason)
    {
        static Biota Copy(WorldObject item) => BiotaConverter.ConvertFromEntityBiota(item.Biota, true);
        var worn = player.EquippedObjects;
        return new LiveCharacter(Version, sprint, seq, DateTimeOffset.UtcNow, reason,
            player.Name, player.Level ?? 0, previous, player.TotalExperience ?? 0, account,
            JsonSerializer.SerializeToElement(player.Character, Json), Copy(player),
            [.. player.GetAllPossessions().Where(item => !worn.ContainsKey(item.Guid)).Select(Copy)],
            [.. worn.Values.Select(Copy)]);
    }

    public Character Validate(string name)
    {
        var row = CharacterRow.Deserialize<Character>(Json);
        if (Format != Version || row is null || row.Id == 0 || row.Id != PlayerRow.Id ||
            !string.Equals(name, Character, StringComparison.OrdinalIgnoreCase) || row.Name != Character ||
            string.IsNullOrEmpty(AccountName) || Level < 1 ||
            !PlayerRow.BiotaPropertiesInt.Any(p => p.Type == 25 && p.Value == Level) ||
            (PlayerRow.BiotaPropertiesInt64.FirstOrDefault(p => p.Type == 1)?.Value ?? 0) != Xp ||
            PlayerRow.BiotaPropertiesAttribute.Count != 6 || !new ushort[] { 1, 3, 5 }.All(id => PlayerRow.BiotaPropertiesAttribute2nd.Any(p => p.Type == id)) ||
            PlayerRow.BiotaPropertiesSkill.Count == 0)
        {
            throw new ArgumentException("Incomplete or mismatched live character snapshot");
        }

        var ids = new HashSet<uint> { row.Id };
        foreach (var item in Inventory.Concat(Wielded))
        {
            if (item.Id == 0 || !ids.Add(item.Id))
            {
                throw new ArgumentException("Missing or duplicate item identity in live character snapshot");
            }
        }

        return row;
    }
}

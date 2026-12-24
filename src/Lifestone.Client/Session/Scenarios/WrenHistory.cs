using System.Text.Json;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>Wren alone writes this pairing's history. An attempt survives a new host launch.</summary>
internal static class WrenHistory
{
    internal sealed record Roll(DateTimeOffset AtUtc, uint Target, string Item, int ItemWork,
        string Material, float? BagWork, int? Skill, double? Chance, string Outcome, bool Reconstructed = false);

    private static readonly JsonSerializerOptions Format = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
    private static string Key(uint owner) => FormattableString.Invariant($"tinkers-{owner}");

    internal static List<Roll>? Read(uint owner)
    {
        var key = Key(owner);
        var text = WrenOffice.Read(key);
        if (text is null) return WrenOffice.Exists(key) ? null : [];
        try
        {
            return JsonSerializer.Deserialize<List<Roll>>(text, Format);
        }
        catch (JsonException)
        {
            // Never overwrite a history we couldn't read with an empty list.
            return null;
        }
    }

    internal static void WriteStatus(Utf8JsonWriter writer, uint owner) =>
        JsonSerializer.Serialize(writer, Read(owner), Format);

    internal static bool Begin(uint owner, Roll roll)
    {
        var rows = Read(owner);
        if (rows is null || rows.Any(r => r.Target == roll.Target)) return false;
        rows.Add(roll);
        WrenOffice.Publish(Key(owner), JsonSerializer.Serialize(rows, Format));
        return true;
    }

    internal static void Resolve(uint owner, uint target, bool destroyed, Appraisal? returned = null)
    {
        var rows = Read(owner);
        if (rows is null) return;
        var index = rows.FindIndex(r => r.Target == target && r.Outcome == "unconfirmed");
        if (index < 0) return;
        var row = rows[index];
        if (!destroyed && (returned is not { Success: true } || returned.Guid != target ||
            !(row.Material == "Red Garnet" ? WarFactor.RendsFire(returned) : WornPiece.HasPeridot(returned.Ints)))) return;
        rows[index] = row with { Outcome = destroyed ? "destroyed" : "success" };
        WrenOffice.Publish(Key(owner), JsonSerializer.Serialize(rows, Format));
    }
}

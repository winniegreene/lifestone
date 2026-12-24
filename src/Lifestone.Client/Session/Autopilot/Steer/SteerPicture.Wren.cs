using System.Text.Json;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Credentials;
using Lifestone.Client.Session.Scenarios;

namespace Lifestone.Client.Session.Autopilot.Steer;

public static partial class SteerPicture
{
    // Wren's process owns this view. Keep the full inventory out of the frequently polled status.
    internal static string WrenSheet(IGameSessionView session, DateTimeOffset utc) => SteerJson.Text(w =>
    {
        var state = session.State;
        var self = state.Self;
        var q = self.Qualities;
        w.WriteStartObject();
        w.WriteString("guid", SteerJson.Guid(self.Guid));
        w.WriteString("name", self.Name);
        w.WriteString("at_utc", SteerJson.Utc(utc));
        w.WriteNumber("level", q.Level);
        w.WriteNumber("xp", q.TotalExperience);
        w.WriteNumber("unassigned", q.AvailableExperience);
        WriteNullable(w, "burden", self.Inventory.Burden);
        WriteVital(w, "health", q, HealthMax);
        WriteVital(w, "stamina", q, StaminaMax);
        WriteVital(w, "mana", q, ManaMax);
        WriteSkills(w, session);
        w.WriteStartArray("attributes");
        foreach (var id in q.Attributes.Keys.Order())
        {
            if (!q.TryGetAttributeLevels(id, out _, out var raw)) continue;
            w.WriteStartObject();
            w.WriteNumber("id", id);
            w.WriteNumber("base", raw);
            w.WriteNumber("current", EnchantmentRules.EnchantAttribute(q.Enchantments, id, raw));
            w.WriteEndObject();
        }
        w.WriteEndArray();
        WriteInventory(w, state);
        WriteEquipped(w, state);
        w.WriteStartObject("details");
        foreach (var guid in self.Inventory.Carried.Select(i => i.Guid).Union(self.Inventory.Equipped.Select(i => i.Guid)))
        {
            if (!state.Objects.TryGet(guid, out var item)) continue;
            w.WriteStartObject(SteerJson.Guid(guid));
            WriteIcon(w, item);
            WriteNullable(w, "burden", item.Weenie.Burden);
            if (state.Appraisals.TryGet(guid, out var appraisal) && appraisal.Success && !appraisal.Spells.IsDefaultOrEmpty)
            {
                w.WriteStartArray("bonuses");
                foreach (var effect in WrenArmor.Effects(appraisal)) w.WriteStringValue(effect.Name);
                w.WriteEndArray();
            }
            w.WriteEndObject();
        }
        w.WriteEndObject();
        w.WriteEndObject();
    });

    private static void WriteWrenSheet(Utf8JsonWriter w, GameState state, DateTimeOffset utc)
    {
        // The two records can straddle a publish. Only use a sheet from the verified snapshot.
        if (state.IsInWorld && WrenOffice.ReadWorkshop(state, utc) is { } snapshot)
        {
            try
            {
                if (WrenOffice.Read("workshop-sheet") is { } text)
                {
                    using var doc = JsonDocument.Parse(text);
                    var row = doc.RootElement;
                    bool Matches(string key, string expected) => row.TryGetProperty(key, out var value) &&
                        value.ValueKind == JsonValueKind.String && value.ValueEquals(expected);
                    if (row.ValueKind == JsonValueKind.Object && Matches("guid", SteerJson.Guid(snapshot.Owner)) &&
                        Matches("name", TestAccounts.WrenCharacter) && Matches("at_utc", SteerJson.Utc(snapshot.AtUtc)))
                    {
                        w.WritePropertyName("wren");
                        row.WriteTo(w);
                        return;
                    }
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
            {
                // As for workshop status, retry on the next refresh.
            }
        }
        w.WriteNull("wren");
    }
}

using System.Text.Json;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>Wren alone writes this pairing's history. An attempt survives a new host launch.</summary>
internal static class WrenHistory
{
    internal sealed record Roll(DateTimeOffset AtUtc, uint Target, string Item, int ItemWork,
        string Material, float? BagWork, int? Skill, double? Chance, string Outcome, bool Reconstructed = false,
        int Slot = 1, int? ExpectedFire = null, uint AutoWcid = 0, int? ExpectedArmor = null, int? ExpectedMana = null,
        int? PlannedThrough = null, double? SeriesSurvival = null, int? ExpectedBludgeon = null);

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

    internal static bool CanFollow(uint owner, uint target, int work, int slot) =>
        Read(owner) is { } rows && CanFollow(rows, target, work, slot);

    private static bool CanFollow(List<Roll> rows, uint target, int work, int slot)
    {
        var prior = rows.Where(r => r.Target == target).ToArray();
        return slot is 2 or 3 && prior.Length == slot - 1 &&
            prior.All(r => r.ItemWork == work && r.Outcome == "success") &&
            prior[0] is { Material: "Red Garnet", Slot: 1 } &&
            (slot == 2 || prior[1] is { Material: WrenGreen.Material, Slot: 2 });
    }

    // An automatic series must originate in a new spare job. Old history and explicit
    // orders default to AutoWcid zero, so neither can silently opt into more rolls.
    internal static double Survival(IReadOnlyList<Roll> prior, uint wcid, int work, int used, bool caster)
    {
        var imbue = WrenCasters.Native(wcid) == WrenCasters.Bludgeon ? WrenCasters.WhiteSapphire : "Red Garnet";
        if (wcid == 0 || used is < 1 or >= WrenFollowups.Limit || prior.Count != used ||
            prior[0].Material != (caster ? imbue : "Peridot")) return 0;
        var probability = 1.0;
        for (var i = 0; i < prior.Count; i++)
        {
            var r = prior[i];
            if (r.AutoWcid != wcid || r.ItemWork != work || r.Slot != i + 1 || r.Outcome != "success") return 0;
            if (i == 0) continue;
            if (r.Chance is not (> 0 and <= 1) || (caster
                ? r.Material is not (WrenGreen.Material or WrenFollowups.Opal)
                : r.Material != WrenFollowups.Steel)) return 0;
            probability *= r.Chance.Value;
        }
        return probability;
    }

    private static bool NewSlot(List<Roll> rows, Roll roll)
    {
        if (roll.Slot == 1) return roll.Material is ("Red Garnet" or WrenCasters.WhiteSapphire or "Peridot" or "Foolproof Peridot") &&
            !rows.Any(r => r.Target == roll.Target);
        if (roll.AutoWcid == 0) return roll.Material == WrenGreen.Material && roll.ExpectedFire != null &&
            CanFollow(rows, roll.Target, roll.ItemWork, roll.Slot);
        var prior = rows.Where(r => r.Target == roll.Target).ToArray();
        var survival = Survival(prior, roll.AutoWcid, roll.ItemWork, roll.Slot - 1, roll.Material != WrenFollowups.Steel);
        if (roll.Chance is not (> 0 and <= 1) || survival * roll.Chance.Value < WrenFollowups.SurvivalFloor) return false;
        return roll.Material switch
        {
            WrenGreen.Material => WrenCasters.Native(roll.AutoWcid) == WrenCasters.Bludgeon
                ? roll.ExpectedBludgeon is > 0 : roll.ExpectedFire is > 0,
            WrenFollowups.Steel => roll.ExpectedArmor is > 0,
            WrenFollowups.Opal => roll.ExpectedMana is > 0 && !prior.Any(r => r.Material == WrenFollowups.Opal),
            _ => false,
        };
    }

    internal static bool Begin(uint owner, Roll roll)
    {
        var rows = Read(owner);
        if (rows is null || !NewSlot(rows, roll)) return false;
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
        if (!destroyed)
        {
            if (returned is not { Success: true } || returned.Guid != target) return;
            if (row.Slot > 1 && (returned.Int(171) != row.Slot || returned.Workmanship != row.ItemWork)) return;
            var element = WrenCasters.Native(row.AutoWcid) == WrenCasters.Bludgeon ? WrenCasters.Bludgeon : WrenCasters.Fire;
            var expected = element == WrenCasters.Bludgeon ? row.ExpectedBludgeon : row.ExpectedFire;
            var confirmed = row.Material switch
            {
                "Red Garnet" => WarFactor.RendsFire(returned),
                WrenCasters.WhiteSapphire => WarFactor.Rends(returned, WrenCasters.Bludgeon) &&
                    returned.Int(SelfEquipJudge.DamageTypeInt) == WrenCasters.Bludgeon,
                WrenGreen.Material => WarFactor.Rends(returned, element) && returned.Int(SelfEquipJudge.DamageTypeInt) == element &&
                    expected is > 0 && WrenGreen.Bonus(returned, CasterFold.None) == expected,
                WrenFollowups.Steel => WornPiece.HasPeridot(returned.Ints) && ArmourBase.Level(returned) == row.ExpectedArmor,
                WrenFollowups.Opal => WarFactor.Rends(returned, element) && WrenFollowups.ManaBonus(returned) == row.ExpectedMana,
                "Peridot" or "Foolproof Peridot" => WornPiece.HasPeridot(returned.Ints),
                _ => false,
            };
            if (!confirmed) return;
        }
        rows[index] = row with { Outcome = destroyed ? "destroyed" : "success" };
        WrenOffice.Publish(Key(owner), JsonSerializer.Serialize(rows, Format));
    }
}

using System.Text.Json;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Credentials;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios;

namespace Lifestone.Client.Session.Autopilot.Steer;

public static partial class SteerPicture
{
    private static void WriteWorkshop(Utf8JsonWriter w, GameState state, DateTimeOffset utc)
    {
        var goals = SalvageGoals.For(state);
        var paired = WrenOffice.Paired(state);
        var wren = state.IsInWorld ? WrenOffice.ReadWorkshop(state, utc) : null;
        var inventoryKnown = state.IsInWorld && state.Self.Inventory.IsKnown && state.Self.Inventory.ListsComplete;
        var (missed, retained, queued, salvagedByMaterial) = goals.Ledger.Counts();

        w.WriteStartObject("workshop");
        w.WriteString("mode", goals.Mode.ToString().ToLowerInvariant());
        w.WriteBoolean("paired", paired);
        w.WriteNumber("salvaged", salvagedByMaterial.Values.Sum());
        w.WriteNumber("missed", missed);
        w.WriteNumber("retained", retained);
        w.WriteNumber("queued", queued);
        if (paired && state.Self.Guid != 0)
        {
            w.WritePropertyName("tinkers");
            WrenHistory.WriteStatus(w, state.Self.Guid);
        }

        if (wren is null)
        {
            w.WriteNull("wren");
        }
        else
        {
            w.WriteStartObject("wren");
            w.WriteString("name", TestAccounts.WrenCharacter);
            w.WriteString("guid", SteerJson.Guid(wren.Owner));
            w.WriteString("at_utc", SteerJson.Utc(wren.AtUtc));
            WriteNullable(w, "level", wren.Level);
            w.WriteString("stage", wren.Stage);
            WriteNullable(w, "leadership", wren.Leadership);
            WriteNullable(w, "armor_tinkering", wren.ArmorTinkering);
            WriteNullable(w, "weapon_tinkering", wren.WeaponTinkering);
            WriteNullable(w, "item_tinkering", wren.ItemTinkering);
            WriteNullable(w, "magic_item_tinkering", wren.MagicItemTinkering);
            WriteNullable(w, "casters", wren.Casters);
            WriteNullable(w, "work_armor", wren.WorkArmor);
            w.WriteString("job", WrenOffice.JobFor(wren.Job, state.Self.Guid));
            w.WriteEndObject();
        }

        w.WriteStartArray("materials");
        foreach (var (id, want) in goals.Wants.OrderBy(row => row.Key))
        foreach (var band in want.Bands)
        {
            if (SalvageMaterials.ById(id) is not { } material) continue;

            var bags = SalvageGoals.HeldBags(state, id, band);
            var full = bags.Where(b => b.Units >= SalvageMaterials.BagUnits).Select(b => b.Guid).ToHashSet();
            var partial = bags.Where(b => b.Units < SalvageMaterials.BagUnits).Sum(b => b.Units);
            var wrenCount = inventoryKnown && wren?.Bags is { } stock
                ? WrenOffice.CountBags(full, id, stock, band) - full.Count : (int?)null;
            var stored = state.IsInWorld && !paired && !band.Split
                ? BankBook.Shared.Pieces.Count(p => p.Wcid == material.BagWcid && SalvageGoals.FullByName(p.Name)) +
                    VillaChestMemory.For(state).Everything()
                        .Where(p => p.Wcid == material.BagWcid && SalvageGoals.FullByName(p.Name) && !full.Contains(p.Guid))
                        .DistinctBy(p => p.Guid).Count()
                : (int?)null;

            w.WriteStartObject();
            w.WriteString("name", band.Label(material.Name));
            WriteNullable(w, "held", inventoryKnown ? full.Count : null);
            WriteNullable(w, "partial", inventoryKnown ? partial : null);
            WriteNullable(w, "wren", wrenCount);
            WriteNullable(w, "stored", stored);
            w.WriteNumber("target", band.Target);
            w.WriteNumber("min_workmanship", band.Minimum);
            w.WriteNumber("salvaged", band.Split ? goals.Ledger.SalvagedIn(id, band) : salvagedByMaterial.GetValueOrDefault(id));
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteEndObject();
    }
}

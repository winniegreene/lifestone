using System.Globalization;
using System.Text.Json;

namespace Lifestone.FightSim;

/// <summary>
/// What a sheet file must hold before a fight is built on it (<c>--her-sheet</c>, docs/fight-sim.md, "Her sheet as a file"): her save, the shard rows ACE restores her from (her character row, her biota with
/// its attributes, vitals and skills, and a row for each item she holds or wields), the account name her casts' formulas are hashed from, and her figures, which the her built from the rows is checked against.
/// Plain C# with no ACE type, so the client tests prove it on made-up files. The table and column names are ACE's shard schema's.
/// </summary>
internal static class SheetCheck
{
    /// <summary>The format of the save a sheet holds; a sheet of another format is refused.</summary>
    public const int Format = 1;

    /// <summary>Her figures, which the her built from the save must match: what dungeon-fit's key and the fights read of her.</summary>
    public static readonly string[] Figures = ["attributes", "vitals", "skills", "spells", "wielded", "enchantments"];

    /// <summary>What <paramref name="sheet"/> lacks of what a fight needs, each named; empty when nothing is missing.</summary>
    public static IReadOnlyList<string> Lacks(JsonElement sheet)
    {
        var lacks = new List<string>();
        if (sheet.ValueKind != JsonValueKind.Object)
        {
            return ["a JSON object"];
        }

        foreach (var figure in Figures)
        {
            if (!sheet.TryGetProperty(figure, out var f) || f.ValueKind != JsonValueKind.Array)
            {
                lacks.Add($"her figures' '{figure}'");
            }
        }

        if (!sheet.TryGetProperty("save", out var save) || save.ValueKind != JsonValueKind.Object)
        {
            lacks.Add("her save (the shard rows ACE restores her from; a sheet written before fight-sim recorded them holds only her figures, and nothing of her gear but its names)");
            return lacks;
        }

        if (!save.TryGetProperty("format", out var format) || format.ValueKind != JsonValueKind.Number || format.GetInt32() != Format)
        {
            lacks.Add(string.Create(CultureInfo.InvariantCulture, $"a save of format {Format}"));
            return lacks;
        }

        if (!save.TryGetProperty("account_name", out var account) || account.ValueKind != JsonValueKind.String || account.GetString() is not { Length: > 0 })
        {
            lacks.Add("her account's name (her casts' gestures are hashed from it: ACE SpellFormula.GetPlayerFormula)");
        }

        if (!save.TryGetProperty("character_id", out var idElement) || !idElement.TryGetUInt32(out var id))
        {
            lacks.Add("her character id");
            return lacks;
        }

        if (!save.TryGetProperty("tables", out var tables) || tables.ValueKind != JsonValueKind.Object)
        {
            lacks.Add("the save's tables");
            return lacks;
        }

        IEnumerable<JsonElement> Rows(string table) => tables.TryGetProperty(table, out var rows) && rows.ValueKind == JsonValueKind.Array ? rows.EnumerateArray() : [];
        static bool Is(JsonElement row, string column, uint value) => row.TryGetProperty(column, out var v) && v.TryGetUInt32(out var u) && u == value;
        if (!Rows("character").Any(r => Is(r, "id", id)))
        {
            lacks.Add(string.Create(CultureInfo.InvariantCulture, $"her character row (character id 0x{id:X8})"));
        }

        var biotas = Rows("biota").Select(r => r.TryGetProperty("id", out var v) && v.TryGetUInt32(out var u) ? u : 0).ToHashSet();
        if (!biotas.Contains(id))
        {
            lacks.Add(string.Create(CultureInfo.InvariantCulture, $"her biota row (0x{id:X8})"));
        }

        foreach (var (table, what) in new[] { ("biota_properties_attribute", "her attributes"), ("biota_properties_attribute_2nd", "her vitals"), ("biota_properties_skill", "her skills") })
        {
            if (!Rows(table).Any(r => Is(r, "object_Id", id)))
            {
                lacks.Add($"{what} ({table})");
            }
        }

        foreach (var list in new[] { "inventory", "wielded" })
        {
            if (!save.TryGetProperty(list, out var ids) || ids.ValueKind != JsonValueKind.Array)
            {
                lacks.Add($"the list of what she {(list == "wielded" ? "wields" : "carries")} ('{list}')");
                continue;
            }

            foreach (var item in ids.EnumerateArray())
            {
                if (!item.TryGetUInt32(out var itemId) || !biotas.Contains(itemId))
                {
                    lacks.Add(string.Create(CultureInfo.InvariantCulture, $"the biota row of the item {item.GetRawText()} she {(list == "wielded" ? "wields" : "carries")}"));
                }
            }
        }

        return lacks;
    }
}

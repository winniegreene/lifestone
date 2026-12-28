using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Lifestone.Client.Session.Rating;

/// <summary>
/// A built <see cref="HerSheet"/> as a file: the game writes her live sheet at each rated pick, and a reader in another process (the MCP's <c>rate</c>) rates on exactly it. Only the numbers the sheet holds are written; what
/// it works out from them (<see cref="HerSheet.Rest"/>, <see cref="HerSheet.SpellResistance"/>) is worked out again by the reader. docs/rating.md, "In play".
/// </summary>
public static class HerSheetJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { StoredOnly } },
    };

    private static readonly JsonSerializerOptions KeyOptions = new(Options) { WriteIndented = false };

    public static string Write(HerSheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        return JsonSerializer.Serialize(sheet, Options);
    }

    /// <summary>The sheet's numbers on one line: two sheets with the same key hold the same numbers, so a score of one is the other's (the outfit search's memo, <see cref="Quartermaster.OutfitFastMemo"/>).</summary>
    /// <param name="sheet">The sheet.</param>
    public static string Key(HerSheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        return JsonSerializer.Serialize(sheet, KeyOptions);
    }

    // The combat memo consumes UTF-8 directly. Avoid an intermediate UTF-16 copy of every trial sheet.
    internal static byte[] KeyBytes(HerSheet sheet) => JsonSerializer.SerializeToUtf8Bytes(sheet, KeyOptions);

    public static HerSheet Read(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        return JsonSerializer.Deserialize<HerSheet>(json, Options) ?? throw new InvalidDataException("the sheet file holds no sheet");
    }

    /// <summary>The same on the dats of <paramref name="tables"/>: what a swing does is worked out from them, and a file holds none of it.</summary>
    public static HerSheet Read(string json, HerTables tables)
    {
        ArgumentNullException.ThrowIfNull(tables);
        return Read(json).Over(tables);
    }

    /// <summary>Keeps the properties a value is stored in: one with no setter is worked out from the others.</summary>
    private static void StoredOnly(JsonTypeInfo info)
    {
        if (info.Kind != JsonTypeInfoKind.Object)
        {
            return;
        }

        for (var i = info.Properties.Count - 1; i >= 0; i--)
        {
            if (info.Properties[i].Set is null)
            {
                info.Properties.RemoveAt(i);
            }
        }
    }
}

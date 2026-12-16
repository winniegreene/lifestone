using System.Numerics;
using System.Text.Json;

namespace Lifestone.Client.Session.Grounds.Maps;

/// <summary>
/// The world SQL's facts the spot ranking reads about doors (docs/dungeon-fit.md, "Doors"): each placed row's facing, and each weenie's PropertyBool Locked 3, DefaultOpen 34 and DefaultLocked 35, PropertyInt
/// ItemUseable 16 and ResistLockpick 38, PropertyString LockCode 12 and PropertyFloat ResetInterval 11 (ACE.Entity/Enum/Properties @95ef426d). Read once a run, for every map.
/// </summary>
internal sealed class SpotDoorFacts
{
    private readonly Dictionary<uint, Quaternion> _facing = [];
    private readonly HashSet<uint> _locked = [];
    private readonly HashSet<uint> _open = [];
    private readonly Dictionary<(uint Wcid, int Type), int> _ints = [];
    private readonly Dictionary<uint, string> _lockCodes = [];
    private readonly Dictionary<uint, double> _resets = [];

    /// <summary>Reads the facts from the world SQL zip in <paramref name="zip"/> (left open; the host opened it).</summary>
    public static SpotDoorFacts Read(Stream zip)
    {
        var facts = new SpotDoorFacts();
        var tables = WorldSqlDump.ReadZip(zip, new Dictionary<string, Func<SqlRow, bool>>(StringComparer.Ordinal)
        {
            // Only the facing is kept of each placed row: the table is the dump's largest.
            ["landblock_instance"] = r =>
            {
                facts._facing[(uint)r.L("guid")] = new Quaternion((float)r.F("angles_X"), (float)r.F("angles_Y"), (float)r.F("angles_Z"), (float)r.F("angles_W", 1));
                return false;
            },
            ["weenie_properties_bool"] = r => r.L("type") is 3 or 34 or 35,
            ["weenie_properties_int"] = r => r.L("type") is 16 or 38,
            ["weenie_properties_string"] = r => r.L("type") == 12,
            ["weenie_properties_float"] = r => r.L("type") == 11,
        });
        IEnumerable<SqlRow> Rows(string t) => tables.TryGetValue(t, out var table) ? table.View() : [];
        foreach (var r in Rows("weenie_properties_bool"))
        {
            // A bit(1) value is dumped as one raw byte in quotes: 0x01 true, '\0' false.
            if (r.Raw("value") switch { long l => l != 0, string s => s.Length > 0 && s[0] != '\0' && s != "0", _ => false })
            {
                (r.L("type") == 34 ? facts._open : facts._locked).Add((uint)r.L("object_Id"));
            }
        }

        foreach (var r in Rows("weenie_properties_int"))
        {
            facts._ints[((uint)r.L("object_Id"), (int)r.L("type"))] = (int)r.L("value");
        }

        foreach (var r in Rows("weenie_properties_string"))
        {
            facts._lockCodes[(uint)r.L("object_Id")] = r.S("value") ?? string.Empty;
        }

        foreach (var r in Rows("weenie_properties_float"))
        {
            facts._resets[(uint)r.L("object_Id")] = r.F("value");
        }

        return facts;
    }

    /// <summary>The map's doors with their weenies' lock and use, their rows' headings (the facing turning +Y), and the levers and plates of the map linked to them.</summary>
    public IReadOnlyList<RouteDoor> Doors(DungeonMap map)
    {
        var objects = map.Objects ?? [];
        var byGuid = objects.ToDictionary(o => o.Guid);
        return [.. objects.Where(o => o.Kind == "door").Select(o =>
        {
            var heading = _facing.TryGetValue(o.Guid, out var q) ? Vector3.Transform(Vector3.UnitY, q) with { Z = 0 } : Vector3.Zero;
            heading = heading.LengthSquared() > 1e-6f ? Vector3.Normalize(heading) : Vector3.Zero;
            return new RouteDoor(o.Guid, o.Wcid, o.Name, o.Cell, o.Point, heading, _locked.Contains(o.Wcid),
                _ints.TryGetValue((o.Wcid, 38), out var resist) ? resist : null,
                _lockCodes.GetValueOrDefault(o.Wcid),
                !(_ints.TryGetValue((o.Wcid, 16), out var usable) && usable == 1),
                _resets.TryGetValue(o.Wcid, out var reset) ? reset : 30.0,
                [.. o.Links.Where(byGuid.ContainsKey).Select(g => byGuid[g])])
            { StandsOpen = _open.Contains(o.Wcid) };
        })];
    }

    /// <summary>
    /// The key codes she holds: PropertyString KeyCode 13 of the items in her save (the sheet's <c>save.tables.biota_properties_string</c>, her own row left out), and <see cref="SpotRanking.AnyLockKey"/> for an item
    /// with PropertyBool OpensAnyLock 62. Empty without a sheet (<paramref name="sheetJson"/> null).
    /// </summary>
    public static IReadOnlySet<string> Keys(string? sheetJson)
    {
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (sheetJson is null)
        {
            return keys;
        }

        using var doc = JsonDocument.Parse(sheetJson);
        if (!doc.RootElement.TryGetProperty("save", out var save) || !save.TryGetProperty("tables", out var tables))
        {
            return keys;
        }

        var me = save.TryGetProperty("character_id", out var id) ? id.GetInt64() : -1;
        IEnumerable<JsonElement> Rows(string table) => tables.TryGetProperty(table, out var rows) && rows.ValueKind == JsonValueKind.Array ? rows.EnumerateArray() : [];
        foreach (var r in Rows("biota_properties_string").Where(r => r.GetProperty("object_Id").GetInt64() != me && r.GetProperty("type").GetInt32() == 13))
        {
            if (r.GetProperty("value").GetString() is { Length: > 0 } code)
            {
                keys.Add(code);
            }
        }

        if (Rows("biota_properties_bool").Any(r => r.GetProperty("object_Id").GetInt64() != me && r.GetProperty("type").GetInt32() == 62 && r.GetProperty("value") is var v && (v.ValueKind == JsonValueKind.True || (v.ValueKind == JsonValueKind.Number && v.GetInt32() != 0))))
        {
            keys.Add(SpotRanking.AnyLockKey);
        }

        return keys;
    }
}

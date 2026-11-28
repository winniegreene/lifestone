using System.Numerics;

namespace Lifestone.Client.Session.Grounds.Maps;

/// <summary>
/// The pinned world SQL as the dungeon maps read it (M7 head start, docs/dungeon-maps.md): every placed portal with its destination, and per landblock the generators, slots and creatures
/// <see cref="GroundDraft"/>'s world half finds (<see cref="Draft"/>). Two streaming passes over the dump's zip, read-only, no database: the first keeps the tables a draft reads, with every landblock_instance row in a
/// room; the second, the placed portals outside rooms (the weenie table comes after the instances in the dump, so the first pass cannot know them). Thread-safe once read.
/// </summary>
internal sealed class MapWorld
{
    /// <summary>WeenieType Portal (ACE.Entity/Enum/WeenieType.cs @95ef426d).</summary>
    internal const int PortalType = 7;

    /// <summary>PropertyString QuestRestriction (ACE.Entity/Enum/Properties/PropertyString.cs:62 @95ef426d): a portal with one lets through only a player with the quest (Portal.cs:246-255).</summary>
    internal const int QuestRestrictionProperty = 37;

    private const string Instances = "landblock_instance";

    private readonly IReadOnlyDictionary<string, SqlTable> _shared;
    private readonly string[] _instanceColumns;
    private readonly Dictionary<ushort, List<object?[]>> _rows;

    private MapWorld(string source, IReadOnlyDictionary<string, SqlTable> shared, string[] instanceColumns, Dictionary<ushort, List<object?[]>> rows, IReadOnlyList<MapPortal> portals)
    {
        Source = source;
        _shared = shared;
        _instanceColumns = instanceColumns;
        _rows = rows;
        Portals = portals;
    }

    /// <summary>The dump's file name.</summary>
    public string Source { get; }

    /// <summary>Every placed portal with a destination, by guid.</summary>
    public IReadOnlyList<MapPortal> Portals { get; }

    /// <summary>Reads the dump.</summary>
    /// <param name="zip">The dump's zip, seekable (the second pass rewinds it); left open.</param>
    /// <param name="source">The dump's file name, for the maps' headers.</param>
    public static MapWorld Read(Stream zip, string source)
    {
        ArgumentNullException.ThrowIfNull(zip);
        if (!zip.CanSeek)
        {
            throw new ArgumentException("the maps read the dump twice: the zip stream must be seekable", nameof(zip));
        }

        // The draft's own tables (GroundDraft.WorldTables), with every room's instances, the quest restriction among the strings, and no town tables (the maps draft no town).
        var wanted = new Dictionary<string, Func<SqlRow, bool>>(GroundDraft.WorldTables(0), StringComparer.Ordinal)
        {
            [Instances] = r => DungeonSplit.IsRoom((uint)r.L("obj_Cell_Id")),
            ["weenie_properties_string"] = r => r.L("type") is GroundDraft.NameProperty or QuestRestrictionProperty,
            ["weenie_properties_float"] = r => r.L("type") is GroundDraft.RegenerationIntervalProperty or GroundDraft.SellPriceProperty or DefaultScaleProperty,
            ["weenie_properties_d_i_d"] = r => r.L("type") == SetupProperty,
        };
        wanted.Remove("spell");
        wanted.Remove("weenie_properties_create_list");
        var tables = WorldSqlDump.ReadZip(zip, wanted);

        IEnumerable<SqlRow> Rows(string table) => tables.TryGetValue(table, out var t) ? t.View() : [];
        var portalWeenies = Rows("weenie").Where(r => r.L("type") == PortalType).Select(r => (uint)r.L("class_Id")).ToHashSet();
        zip.Position = 0;
        var outside = WorldSqlDump.ReadZip(zip, new Dictionary<string, Func<SqlRow, bool>>(StringComparer.Ordinal)
        {
            [Instances] = r => !DungeonSplit.IsRoom((uint)r.L("obj_Cell_Id")) && portalWeenies.Contains((uint)r.L("weenie_Class_Id")),
        });

        var instances = tables.TryGetValue(Instances, out var inst) ? inst : null;
        var columns = instances?.Columns ?? (outside.TryGetValue(Instances, out var o) ? o.Columns : []);
        var rows = new Dictionary<ushort, List<object?[]>>();
        foreach (var row in instances?.View() ?? [])
        {
            var block = (ushort)((uint)row.L("obj_Cell_Id") >> 16);
            if (!rows.TryGetValue(block, out var list))
            {
                rows[block] = list = [];
            }

            list.Add(row.Values);
        }

        var names = Rows("weenie_properties_string").Where(r => r.L("type") == GroundDraft.NameProperty).GroupBy(r => (uint)r.L("object_Id")).ToDictionary(g => g.Key, g => g.First().S("value") ?? "(no name)");
        var quests = Rows("weenie_properties_string").Where(r => r.L("type") == QuestRestrictionProperty).GroupBy(r => (uint)r.L("object_Id")).ToDictionary(g => g.Key, g => g.First().S("value"));
        Dictionary<uint, int> IntsOf(int type) => Rows("weenie_properties_int").Where(r => r.L("type") == type).GroupBy(r => (uint)r.L("object_Id")).ToDictionary(g => g.Key, g => (int)g.First().L("value"));
        var minLevels = IntsOf(GroundDraft.MinLevelProperty);
        var maxLevels = IntsOf(GroundDraft.MaxLevelProperty);
        var bitmasks = IntsOf(GroundDraft.PortalBitmaskProperty);
        var destinations = Rows("weenie_properties_position").Where(r => r.L("position_Type") == GroundDraft.DestinationPosition).GroupBy(r => (uint)r.L("object_Id")).ToDictionary(g => g.Key, g => g.First());
        var portals = new List<MapPortal>();
        foreach (var row in (instances?.View() ?? []).Concat(outside.TryGetValue(Instances, out var more) ? more.View() : []))
        {
            var wcid = (uint)row.L("weenie_Class_Id");
            if (!portalWeenies.Contains(wcid) || !destinations.TryGetValue(wcid, out var d) || d.L("obj_Cell_Id") == 0)
            {
                continue;
            }

            var at = OriginOf(row);
            var to = new Vector3((float)d.F("origin_X"), (float)d.F("origin_Y"), (float)d.F("origin_Z"));
            portals.Add(new MapPortal(
                (uint)row.L("guid"),
                wcid,
                names.GetValueOrDefault(wcid, "(no name)"),
                GroundDraft.OutdoorCell((uint)row.L("obj_Cell_Id"), at),
                at,
                GroundDraft.OutdoorCell((uint)d.L("obj_Cell_Id"), to),
                to,
                minLevels.TryGetValue(wcid, out var min) ? min : null,
                maxLevels.TryGetValue(wcid, out var max) ? max : null,
                quests.GetValueOrDefault(wcid))
            {
                Facing = new Quaternion((float)row.F("angles_X"), (float)row.F("angles_Y"), (float)row.F("angles_Z"), (float)row.F("angles_W", 1)),
                Bitmask = bitmasks.TryGetValue(wcid, out var bits) ? bits : null,
            });
        }

        return new MapWorld(source, tables, columns, rows, [.. portals.OrderBy(p => p.Guid)]);
    }

    /// <summary>The doors, levers, pressure plates and hot spots placed in <paramref name="cells"/> of <paramref name="landblock"/>, with what each is linked to, by guid.</summary>
    /// <param name="landblock">The landblock's high word.</param>
    /// <param name="cells">The dungeon's cells there.</param>
    public IReadOnlyList<MapObject> ObjectsIn(ushort landblock, IReadOnlySet<uint> cells)
    {
        var objects = new List<MapObject>();
        if (!_shared.TryGetValue("weenie", out var weenies) || !_rows.TryGetValue(landblock, out var rows))
        {
            return objects;
        }

        _kinds ??= weenies.View().Select(r => ((uint)r.L("class_Id"), r.L("type") switch { DoorType => "door", SwitchType => "lever", PressurePlateType => "plate", HotSpotType => "hotspot", _ => null }))
            .Where(k => k.Item2 is not null).ToDictionary(k => k.Item1, k => k.Item2!);
        _names ??= _shared.TryGetValue("weenie_properties_string", out var strings)
            ? strings.View().Where(r => r.L("type") == GroundDraft.NameProperty).GroupBy(r => (uint)r.L("object_Id")).ToDictionary(g => g.Key, g => g.First().S("value") ?? "(no name)")
            : [];
        _links ??= _shared.TryGetValue("landblock_instance_link", out var links)
            ? links.View().GroupBy(r => (uint)r.L("parent_GUID")).ToDictionary(g => g.Key, g => (IReadOnlyList<uint>)[.. g.Select(r => (uint)r.L("child_GUID")).Order()])
            : [];
        _setups ??= _shared.TryGetValue("weenie_properties_d_i_d", out var dids)
            ? dids.View().Where(r => r.L("type") == SetupProperty).GroupBy(r => (uint)r.L("object_Id")).ToDictionary(g => g.Key, g => (uint)g.First().L("value"))
            : [];
        _scales ??= _shared.TryGetValue("weenie_properties_float", out var floats)
            ? floats.View().Where(r => r.L("type") == DefaultScaleProperty).GroupBy(r => (uint)r.L("object_Id")).ToDictionary(g => g.Key, g => (float)g.First().F("value"))
            : [];
        var table = new SqlTable(Instances, _instanceColumns);
        foreach (var values in rows)
        {
            var row = new SqlRow(table, values);
            var wcid = (uint)row.L("weenie_Class_Id");
            var cell = (uint)row.L("obj_Cell_Id");
            if (cells.Contains(cell) && _kinds.TryGetValue(wcid, out var kind))
            {
                var guid = (uint)row.L("guid");
                objects.Add(new MapObject(kind, guid, wcid, _names.GetValueOrDefault(wcid, "(no name)"), cell, OriginOf(row), _links.GetValueOrDefault(guid, []), _setups.GetValueOrDefault(wcid), _scales.GetValueOrDefault(wcid, 1f)));
            }
        }

        return [.. objects.OrderBy(o => o.Guid)];
    }

    /// <summary>PropertyDataId Setup (ACE.Entity/Enum/Properties/PropertyDataId.cs:11 @95ef426d) and PropertyFloat DefaultScale (PropertyFloat.cs:52).</summary>
    internal const int SetupProperty = 1, DefaultScaleProperty = 39;

    /// <summary>WeenieType HotSpot 13, Door 19, PressurePlate 24 and Switch 26 (ACE.Entity/Enum/WeenieType.cs @95ef426d, numbered from Undef 0).</summary>
    internal const int HotSpotType = 13, DoorType = 19, PressurePlateType = 24, SwitchType = 26;

    private Dictionary<uint, string>? _kinds;
    private Dictionary<uint, string>? _names;
    private Dictionary<uint, IReadOnlyList<uint>>? _links;
    private Dictionary<uint, uint>? _setups;
    private Dictionary<uint, float>? _scales;

    /// <summary>The world half of <see cref="GroundDraft"/> for <paramref name="landblock"/>, its town left out: the generators placed in its rooms, their slots, the slots' creatures and the notes.</summary>
    /// <param name="landblock">The landblock's high word.</param>
    /// <param name="arrival">The arrival cell the draft names.</param>
    public DraftWorld Draft(ushort landblock, uint arrival)
    {
        var tables = new Dictionary<string, SqlTable>(_shared, StringComparer.Ordinal);
        var instances = new SqlTable(Instances, _instanceColumns);
        instances.Rows.AddRange(_rows.GetValueOrDefault(landblock, []));
        tables[Instances] = instances;
        return GroundDraft.World(tables, landblock, arrival, home: null, town: false);
    }

    private static Vector3 OriginOf(SqlRow row) => new((float)row.F("origin_X"), (float)row.F("origin_Y"), (float)row.F("origin_Z"));
}

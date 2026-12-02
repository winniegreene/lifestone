using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Lifestone.Client.Session.Grounds;
using Lifestone.Data.Animation;
using Lifestone.Data.World;

namespace Lifestone.Client.Movement.Wayfinding;

/// <summary>A lever (or button, or other switch) that opens a door of <see cref="DoorLevers"/>.</summary>
/// <param name="Guid">The lever's landblock_instance guid.</param>
/// <param name="Wcid">Its weenie class.</param>
/// <param name="At">Where it stands.</param>
/// <param name="Link">The landblock_instance_link row that makes the door its activation target.</param>
/// <param name="SetupId">Its Setup (PropertyDataId 1).</param>
/// <param name="Scale">Its scale (PropertyFloat 39; 1 when the weenie has none).</param>
/// <param name="UseRadius">How near the server must hold her before a Use acts, in metres (PropertyFloat 54; ACE <c>IsWithinUseRadiusOf</c>, <c>WorldObject_Use.cs</c> @95ef426d).</param>
public sealed record DoorLever(uint Guid, uint Wcid, CellFrame At, int Link, uint SetupId, float Scale, float UseRadius);

/// <summary>A door a player cannot Use and its levers.</summary>
/// <param name="Guid">The door's landblock_instance guid.</param>
/// <param name="Wcid">Its weenie class.</param>
/// <param name="At">Where it stands.</param>
/// <param name="SetupId">Its Setup (PropertyDataId 1).</param>
/// <param name="Scale">Its scale (PropertyFloat 39; 1 when the weenie has none).</param>
/// <param name="ResetSeconds">The seconds after the last use at which ACE shuts it again (PropertyFloat 11; <see cref="DoorLevers.DefaultResetSeconds"/> when the weenie has none).</param>
/// <param name="Levers">The levers, one at least.</param>
public sealed record LeveredDoor(uint Guid, uint Wcid, CellFrame At, uint SetupId, float Scale, float ResetSeconds, IReadOnlyList<DoorLever> Levers);

/// <summary>A door-lever file error: the JSON path and the problem.</summary>
public sealed class DoorLeversException(string path, string problem) : Exception($"{DoorLevers.FileName} {path}: {problem}")
{
    /// <summary>The JSON path of the field at fault.</summary>
    public string JsonPath { get; } = path;
}

/// <summary>
/// The world's doors that open only by a linked lever (<c>door-levers.json</c>, whose <c>sources</c> name the SELECTs): the walk's lever step reads it (docs/wayfinding.md, "Lever doors").
/// A missing or unknown field fails at load with its path.
/// </summary>
/// <remarks>
/// ACE @95ef426d: <c>WorldObject.ActivateLinks</c> (<c>WorldObject_Links.cs</c>) has the parent door set the lever's ActivationTarget (<c>Door.SetLinkProperties</c>); a Use of the lever runs
/// <c>Switch.OnActivate</c>, whose base <c>WorldObject.OnActivate</c> activates the door, and <c>Door.ActOnUse</c> opens a shut door and shuts an open one. <c>Door.Reset</c> shuts it again
/// <see cref="LeveredDoor.ResetSeconds"/> after the last use.
/// </remarks>
public sealed class DoorLevers
{
    /// <summary>The file's name.</summary>
    public const string FileName = "door-levers.json";

    /// <summary>The reset interval ACE gives a door whose weenie has none, in seconds (<c>Door.SetEphemeralValues</c>, <c>Door.cs:54</c> @95ef426d).</summary>
    public const float DefaultResetSeconds = 30f;

    /// <summary>The embedded file's logical name (Lifestone.Client.csproj).</summary>
    internal const string ResourceName = "Lifestone.Client.Movement.Wayfinding." + FileName;

    private static readonly Lazy<DoorLevers> Loaded = new(() =>
    {
        using var stream = typeof(DoorLevers).Assembly.GetManifestResourceStream(ResourceName) ?? throw new InvalidOperationException($"the door levers are not embedded ({ResourceName}; Lifestone.Client.csproj)");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    });

    private readonly Dictionary<uint, LeveredDoor> _byGuid;
    private readonly ILookup<ushort, LeveredDoor> _byLandblock;

    /// <summary>A table of <paramref name="doors"/> (a test's own; the world's is <see cref="Default"/>).</summary>
    /// <param name="doors">The doors.</param>
    public DoorLevers(IReadOnlyList<LeveredDoor> doors)
    {
        ArgumentNullException.ThrowIfNull(doors);
        Doors = doors;
        _byGuid = doors.ToDictionary(d => d.Guid);
        _byLandblock = doors.ToLookup(d => (ushort)(d.At.CellId >> 16));
    }

    /// <summary>The embedded file.</summary>
    public static DoorLevers Default => Loaded.Value;

    /// <summary>No door.</summary>
    public static DoorLevers None { get; } = new([]);

    /// <summary>The doors.</summary>
    public IReadOnlyList<LeveredDoor> Doors { get; }

    /// <summary>The door <paramref name="guid"/>, or null when the table does not hold it.</summary>
    public LeveredDoor? Of(uint guid) => _byGuid.GetValueOrDefault(guid);

    /// <summary>The doors of <paramref name="landblock"/>.</summary>
    public IEnumerable<LeveredDoor> In(ushort landblock) => _byLandblock[landblock];

    /// <summary>The cell of a row: its own, or for a row whose cell has no low word (an outdoor landblock_instance row) the outdoor cell its origin lies in (<see cref="GroundDraft.OutdoorCell"/>).</summary>
    public static uint CellOf(uint cell, Vector3 origin) => GroundDraft.OutdoorCell(cell, origin);

    /// <summary>The embedded file's text.</summary>
    public static string ResourceText()
    {
        using var stream = typeof(DoorLevers).Assembly.GetManifestResourceStream(ResourceName) ?? throw new InvalidOperationException($"the door levers are not embedded ({ResourceName}; Lifestone.Client.csproj)");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>Reads a file; throws <see cref="DoorLeversException"/> on any error.</summary>
    /// <param name="json">The text.</param>
    public static DoorLevers Parse(string json)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json);
        }
        catch (JsonException e)
        {
            throw new DoorLeversException("$", "is not JSON: " + e.Message);
        }

        using (doc)
        {
            var root = doc.RootElement;
            Known(root, "$", "key", "name", "sources", "door_kinds", "lever_kinds", "doors");
            _ = Text(root, "$", "key");
            _ = Text(root, "$", "name");
            var sources = Get(root, "$", "sources");
            Known(sources, "$.sources", "world", "rows", "rows_mean", "kinds", "kinds_mean", "rule", "left_out");
            foreach (var name in new[] { "world", "rows", "kinds", "rule" })
            {
                _ = Text(sources, "$.sources", name);
            }

            var doorKinds = Kinds(Get(root, "$", "door_kinds"), "$.door_kinds", door: true);
            var leverKinds = Kinds(Get(root, "$", "lever_kinds"), "$.lever_kinds", door: false);
            var doors = new List<LeveredDoor>();
            var seen = new HashSet<uint>();
            var i = 0;
            foreach (var d in Array(root, "$", "doors"))
            {
                var p = $"$.doors[{i++}]";
                Known(d, p, "guid", "wcid", "cell", "at", "turn", "levers");
                var guid = Hex(d, p, "guid");
                if (!seen.Add(guid))
                {
                    throw new DoorLeversException(p + ".guid", $"0x{guid:X8} is listed twice");
                }

                var wcid = (uint)Whole(d, p, "wcid");
                if (!doorKinds.TryGetValue(wcid, out var kind))
                {
                    throw new DoorLeversException(p + ".wcid", $"{wcid} is not in door_kinds");
                }

                var levers = new List<DoorLever>();
                var j = 0;
                foreach (var l in Array(d, p, "levers"))
                {
                    var q = $"{p}.levers[{j++}]";
                    Known(l, q, "guid", "wcid", "cell", "at", "turn", "link");
                    var leverWcid = (uint)Whole(l, q, "wcid");
                    if (!leverKinds.TryGetValue(leverWcid, out var leverKind))
                    {
                        throw new DoorLeversException(q + ".wcid", $"{leverWcid} is not in lever_kinds");
                    }

                    levers.Add(new DoorLever(Hex(l, q, "guid"), leverWcid, Frame(l, q), Whole(l, q, "link"), leverKind.Setup, leverKind.Scale, leverKind.UseRadius));
                }

                if (levers.Count == 0)
                {
                    throw new DoorLeversException(p + ".levers", "is empty: a door with no lever is not this table's");
                }

                doors.Add(new LeveredDoor(guid, wcid, Frame(d, p), kind.Setup, kind.Scale, kind.Reset ?? DefaultResetSeconds, levers));
            }

            return new DoorLevers(doors);
        }
    }

    private readonly record struct Kind(uint Setup, float Scale, float UseRadius, float? Reset);

    private static Dictionary<uint, Kind> Kinds(JsonElement e, string path, bool door)
    {
        if (e.ValueKind != JsonValueKind.Object)
        {
            throw new DoorLeversException(path, "is not an object");
        }

        var kinds = new Dictionary<uint, Kind>();
        foreach (var k in e.EnumerateObject())
        {
            var p = path + "." + k.Name;
            if (!uint.TryParse(k.Name, NumberStyles.None, CultureInfo.InvariantCulture, out var wcid))
            {
                throw new DoorLeversException(p, "is not a weenie class id");
            }

            if (door)
            {
                Known(k.Value, p, "name", "setup", "reset_s", "use_radius", "scale");
            }
            else
            {
                Known(k.Value, p, "name", "setup", "use_radius", "scale");
            }

            _ = Text(k.Value, p, "name");
            float? reset = null;
            if (door && Get(k.Value, p, "reset_s") is { ValueKind: not JsonValueKind.Null } r)
            {
                reset = r.ValueKind == JsonValueKind.Number && r.GetSingle() > 0f ? r.GetSingle() : throw new DoorLeversException(p + ".reset_s", "is not a positive number or null");
            }

            var scale = k.Value.TryGetProperty("scale", out _) ? Number(k.Value, p, "scale") : 1f;
            kinds[wcid] = new Kind(Hex(k.Value, p, "setup"), scale, Number(k.Value, p, "use_radius"), reset);
        }

        return kinds;
    }

    private static CellFrame Frame(JsonElement e, string path)
    {
        var at = Numbers(e, path, "at", 3);
        var turn = Numbers(e, path, "turn", 4); // w, x, y, z, as landblock_instance holds them
        var origin = new Vector3(at[0], at[1], at[2]);
        return new CellFrame(CellOf(Hex(e, path, "cell"), origin), new AcFrame(origin, Quaternion.Normalize(new Quaternion(turn[1], turn[2], turn[3], turn[0]))));
    }

    private static void Known(JsonElement e, string path, params string[] names)
    {
        if (e.ValueKind != JsonValueKind.Object)
        {
            throw new DoorLeversException(path, "is not an object");
        }

        foreach (var p in e.EnumerateObject())
        {
            if (System.Array.IndexOf(names, p.Name) < 0)
            {
                throw new DoorLeversException(path + "." + p.Name, "is not a known field");
            }
        }
    }

    private static JsonElement Get(JsonElement e, string path, string name) =>
        e.TryGetProperty(name, out var v) ? v : throw new DoorLeversException(path + "." + name, "is missing");

    private static string Text(JsonElement e, string path, string name) =>
        Get(e, path, name) is { ValueKind: JsonValueKind.String } v && v.GetString() is { Length: > 0 } s ? s : throw new DoorLeversException(path + "." + name, "is not a non-empty string");

    private static uint Hex(JsonElement e, string path, string name)
    {
        var s = Text(e, path, name);
        return s.StartsWith("0x", StringComparison.Ordinal) && uint.TryParse(s.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v) ? v : throw new DoorLeversException(path + "." + name, "is not a 0x hex number");
    }

    private static int Whole(JsonElement e, string path, string name) =>
        Get(e, path, name) is { ValueKind: JsonValueKind.Number } v && v.TryGetInt32(out var n) && n > 0 ? n : throw new DoorLeversException(path + "." + name, "is not a positive whole number");

    private static float Number(JsonElement e, string path, string name) =>
        Get(e, path, name) is { ValueKind: JsonValueKind.Number } v && v.GetSingle() > 0f ? v.GetSingle() : throw new DoorLeversException(path + "." + name, "is not a positive number");

    private static IEnumerable<JsonElement> Array(JsonElement e, string path, string name) =>
        Get(e, path, name) is { ValueKind: JsonValueKind.Array } v ? v.EnumerateArray() : throw new DoorLeversException(path + "." + name, "is not an array");

    private static float[] Numbers(JsonElement e, string path, string name, int count)
    {
        var values = Array(e, path, name).Select(v => v.ValueKind == JsonValueKind.Number ? v.GetSingle() : throw new DoorLeversException(path + "." + name, "holds something that is not a number")).ToArray();
        return values.Length == count ? values : throw new DoorLeversException(path + "." + name, $"does not hold {count} numbers");
    }
}

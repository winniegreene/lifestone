using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Lifestone.Client.Session.Grounds.Maps;

/// <summary>
/// A dungeon map as JSON (M7 head start, docs/dungeon-maps.md): snake_case names, points as <c>[x, y, z]</c> to the millimetre, null members left out. The host owns the files: this reads and writes streams only
/// (the client does no file I/O).
/// </summary>
public static class DungeonMapJson
{
    /// <summary>The file format's version. A reader refuses any other, by name. 2: the ways' and portals' wakes and the arrival's (the walk in routed by the spawns), the plates' ways. 3: the slots that reach her (the chase).</summary>
    public const int Version = 3;

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new PointConverter() },
    };

    /// <summary>Writes <paramref name="map"/> to <paramref name="stream"/> (left open).</summary>
    /// <param name="map">The map.</param>
    /// <param name="stream">Where to.</param>
    public static void Write(DungeonMap map, Stream stream)
    {
        ArgumentNullException.ThrowIfNull(map);
        JsonSerializer.Serialize(stream, map, Options);
    }

    /// <summary>The map as a JSON string.</summary>
    /// <param name="map">The map.</param>
    public static string ToJson(DungeonMap map) => JsonSerializer.Serialize(map, Options);

    /// <summary>Reads a map from <paramref name="stream"/>.</summary>
    /// <param name="stream">The file's bytes.</param>
    /// <exception cref="InvalidDataException">The file is not a map, or of another version.</exception>
    public static DungeonMap Read(Stream stream)
    {
        var map = JsonSerializer.Deserialize<DungeonMap>(stream, Options);
        if (map?.Header is null)
        {
            throw new InvalidDataException("TODO(maps-read): the file holds no dungeon map (no header)");
        }

        return map.Header.Version == Version
            ? map
            : throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"TODO(maps-version): {map.Header.Key} is a version {map.Header.Version} dungeon map; this reader reads version {Version} only: convert it again"));
    }

    /// <summary>Reads a map from a JSON string.</summary>
    /// <param name="json">The JSON.</param>
    public static DungeonMap FromJson(string json)
    {
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json));
        return Read(stream);
    }

    /// <summary>A point as <c>[x, y, z]</c>, each to the millimetre.</summary>
    private sealed class PointConverter : JsonConverter<Vector3>
    {
        public override Vector3 Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.StartArray)
            {
                throw new JsonException("a point is an array of three numbers");
            }

            Span<float> xyz = stackalloc float[3];
            for (var i = 0; i < 3; i++)
            {
                reader.Read();
                xyz[i] = reader.GetSingle();
            }

            reader.Read();
            return reader.TokenType == JsonTokenType.EndArray ? new Vector3(xyz[0], xyz[1], xyz[2]) : throw new JsonException("a point is an array of three numbers");
        }

        public override void Write(Utf8JsonWriter writer, Vector3 value, JsonSerializerOptions options)
        {
            writer.WriteStartArray();
            writer.WriteNumberValue(MathF.Round(value.X, 3));
            writer.WriteNumberValue(MathF.Round(value.Y, 3));
            writer.WriteNumberValue(MathF.Round(value.Z, 3));
            writer.WriteEndArray();
        }
    }
}
